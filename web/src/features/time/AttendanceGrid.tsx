import { useQuery } from '@tanstack/react-query';
import { Alert, Pagination, Space, Table, Tooltip, Typography, theme as antdTheme } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import { useMemo, useState } from 'react';
import { api, unwrap, type Schemas } from '@/api/client';
import { dayjs, formatDate } from '@/shared/dates';
import { tx } from '@/i18n';

type Grid = Schemas['AttendanceGridDto'];
type Row = Schemas['AttendanceGridRowDto'];
type Day = Schemas['AttendanceListItemDto'];

/** Ký hiệu ô: công nhập tay luôn là "NT"; còn lại theo trạng thái ngày công (Draft = nhập tay chưa xác nhận). */
export function cellKey(d: Day): string {
  return d.origin === 'Manual' || d.status === 'Draft' ? 'Manual' : d.status;
}

const TONE: Record<string, 'success' | 'warning' | 'error' | 'info' | 'manual' | 'muted'> = {
  Present: 'success', Late_Or_Early: 'warning', Incomplete: 'error', Absent: 'error', Leave: 'info', Manual: 'manual',
};
const LEGEND = ['Present', 'Late_Or_Early', 'Incomplete', 'Absent', 'Leave', 'Manual'];
const hhmm = (iso?: string | null) => (iso ? dayjs(iso).format('HH:mm') : '—');

function useToneColors() {
  const { token } = antdTheme.useToken();
  return (tone: string) => {
    switch (tone) {
      case 'success': return { bg: token.colorSuccessBg, fg: token.colorSuccessText };
      case 'warning': return { bg: token.colorWarningBg, fg: token.colorWarningText };
      case 'error': return { bg: token.colorErrorBg, fg: token.colorErrorText };
      case 'info': return { bg: token.colorInfoBg, fg: token.colorInfoText };
      case 'manual': return { bg: token.colorFillSecondary, fg: token.colorText };
      default: return { bg: 'transparent', fg: token.colorTextQuaternary };
    }
  };
}

/**
 * Bảng công dạng lưới theo kỳ (2026-12-11, chỉ hiển thị – FR-TIME-003 không đổi): mỗi dòng một nhân viên, mỗi cột một ngày; ô ghi ký hiệu trạng thái,
 * rê chuột xem ca, giờ vào–ra, muộn/sớm; bấm ô mở chi tiết ngày công. Cuối dòng cộng giờ công, làm thêm và số ngày theo ký hiệu.
 */
export function AttendanceGrid({ periodId, search, departmentId, onOpen }: {
  periodId: string; search: string; departmentId?: string | null; onOpen: (attendanceId: string) => void;
}) {
  const { token } = antdTheme.useToken();
  const colors = useToneColors();
  const [page, setPage] = useState({ number: 1, size: 20 });
  const q = useQuery({
    queryKey: ['attendance', 'grid', periodId, search, departmentId, page.number, page.size],
    queryFn: () => unwrap(api.GET('/api/v1/Attendance/Grid', {
      params: {
        query: {
          Attendance_Period_ID: periodId, ...(search ? { Search: search } : {}), ...(departmentId ? { Department_ID: departmentId } : {}),
          Page_Number: page.number, Page_Size: page.size,
        },
      },
    })),
  });
  const grid: Grid | undefined = q.data;

  const days = useMemo(() => {
    if (!grid) return [];
    const out: string[] = [];
    for (let d = dayjs(grid.startDate); !d.isAfter(dayjs(grid.endDate)); d = d.add(1, 'day')) out.push(d.format('YYYY-MM-DD'));
    return out;
  }, [grid]);

  const columns: ColumnsType<Row> = [
    {
      title: tx.time.grid.employee, key: 'employee', fixed: 'left', width: 200,
      render: (_, r) => <Space direction="vertical" size={0}><Typography.Text strong>{r.employeeCode}</Typography.Text><Typography.Text type="secondary" ellipsis style={{ maxWidth: 180 }}>{r.employeeName}</Typography.Text></Space>,
    },
    ...days.map((date) => {
      const d = dayjs(date);
      const weekend = d.day() === 0 || d.day() === 6;
      return {
        title: (
          <div style={{ textAlign: 'center', lineHeight: 1.2, color: weekend ? token.colorTextTertiary : undefined }}>
            <div>{d.format('DD')}</div>
            <div style={{ fontSize: 11, fontWeight: 400 }}>{tx.time.grid.weekdays[d.day()]}</div>
          </div>
        ),
        key: date, width: 46, align: 'center' as const,
        onCell: () => ({ style: { padding: 2, background: weekend ? token.colorFillQuaternary : undefined } }),
        render: (_: unknown, r: Row) => {
          const day = r.days.find((x) => x.workDate === date);
          if (!day) return null;
          const key = cellKey(day);
          const c = colors(TONE[key] ?? 'muted');
          const late = day.lateMinutes ?? 0;
          const early = day.earlyMinutes ?? 0;
          const tip = (
            <div>
              <div><b>{formatDate(date)}</b> · {tx.time.grid.symbolNames[key] ?? key}</div>
              {day.shiftCode && <div>{tx.time.sources.shiftCol}: {day.shiftCode}</div>}
              {key !== 'Manual' && <div>{tx.time.sources.roles.In} {hhmm(day.clockIn?.at)} → {tx.time.sources.roles.Out} {hhmm(day.clockOut?.at)}</div>}
              <div>{tx.time.workedTime}: {tx.time.minutes(day.workedMinutes)}</div>
              {(late > 0 || early > 0) && <div>{tx.time.sources.lateEarlyValue(late, early)}</div>}
              <div style={{ opacity: 0.7, marginTop: 4 }}>{tx.time.grid.cellHint}</div>
            </div>
          );
          return (
            <Tooltip title={tip}>
              <button
                type="button"
                aria-label={`${formatDate(date)} ${tx.time.grid.symbolNames[key] ?? key}`}
                onClick={() => onOpen(day.id)}
                style={{
                  width: '100%', minHeight: 30, border: 'none', borderRadius: 6, cursor: 'pointer', fontWeight: 600, fontSize: 12,
                  background: c.bg, color: c.fg, outline: day.pendingApproval ? `1px dashed ${token.colorWarning}` : undefined,
                }}
              >
                {tx.time.grid.symbols[key] ?? '?'}
              </button>
            </Tooltip>
          );
        },
      };
    }),
    {
      title: tx.time.grid.worked, key: 'worked', fixed: 'right', width: 90, align: 'right',
      render: (_, r) => <Typography.Text strong>{tx.time.minutes(r.workedMinutes)}</Typography.Text>,
    },
    {
      title: tx.time.grid.overtime, key: 'overtime', fixed: 'right', width: 90, align: 'right',
      render: (_, r) => (r.overtimeMinutes > 0 ? tx.time.minutes(r.overtimeMinutes) : '—'),
    },
    {
      title: tx.time.grid.legend, key: 'counts', fixed: 'right', width: 170,
      render: (_, r) => {
        const counts: Record<string, number> = {};
        for (const d of r.days) counts[cellKey(d)] = (counts[cellKey(d)] ?? 0) + 1;
        return (
          <Space size={4} wrap>
            {LEGEND.filter((k) => counts[k]).map((k) => {
              const c = colors(TONE[k]);
              return (
                <Tooltip key={k} title={tx.time.grid.symbolNames[k]}>
                  <span style={{ background: c.bg, color: c.fg, borderRadius: 4, padding: '0 6px', fontSize: 12, fontWeight: 600 }}>
                    {tx.time.grid.symbols[k]} {counts[k]}
                  </span>
                </Tooltip>
              );
            })}
          </Space>
        );
      },
    },
  ];

  return (
    <>
      <Table<Row>
        rowKey="employeeId"
        size="small"
        bordered
        loading={q.isFetching}
        dataSource={grid?.rows ?? []}
        columns={columns}
        pagination={false}
        scroll={{ x: 200 + days.length * 46 + 350 }}
      />
      <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginTop: 12, gap: 12, flexWrap: 'wrap' }}>
        <Space size={8} wrap>
          <Typography.Text type="secondary">{tx.time.grid.legend}:</Typography.Text>
          {LEGEND.map((k) => {
            const c = colors(TONE[k]);
            return (
              <span key={k} style={{ display: 'inline-flex', alignItems: 'center', gap: 4 }}>
                <span style={{ background: c.bg, color: c.fg, borderRadius: 4, padding: '0 6px', fontWeight: 600, fontSize: 12 }}>{tx.time.grid.symbols[k]}</span>
                <Typography.Text style={{ fontSize: 12 }}>{tx.time.grid.symbolNames[k]}</Typography.Text>
              </span>
            );
          })}
        </Space>
        <Pagination
          size="small"
          current={page.number}
          pageSize={page.size}
          total={grid?.totalCount ?? 0}
          showSizeChanger
          pageSizeOptions={[10, 20, 50]}
          onChange={(number, size) => setPage({ number: size === page.size ? number : 1, size })}
        />
      </div>
    </>
  );
}

export function PickPeriodNotice() {
  return <Alert type="info" showIcon message={tx.time.grid.pickPeriod} />;
}
