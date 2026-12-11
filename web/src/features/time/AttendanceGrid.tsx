import { DeleteOutlined, SaveOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { Alert, App, Button, DatePicker, Input, Modal, Pagination, Segmented, Select, Space, Table, Tooltip, Typography, theme as antdTheme } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import type { Dayjs } from 'dayjs';
import { useEffect, useMemo, useRef, useState } from 'react';
import { api, unwrap, type Schemas } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { dayjs, formatDate, toDateOnly } from '@/shared/dates';
import { filterOption, useAttendancePeriodOptions } from '@/shared/lookups';
import { ReportFileButtons } from '@/shared/PageParts';
import { DepartmentSelect, EmployeeMultiSelect } from '@/shared/pickers';
import { tx } from '@/i18n';

type Grid = Schemas['AttendanceGridDto'];
type Row = Schemas['AttendanceGridRowDto'];
type Day = Schemas['AttendanceListItemDto'];

/** Ký hiệu ô: công nhập tay luôn là "NT"; còn lại theo trạng thái ngày công (Draft = nhập tay chưa xác nhận). */
export function cellKey(d: Day): string {
  if (d.origin === 'Manual' || d.status === 'Draft') return 'Manual';
  return d.overtimeOnly ? 'Overtime_Only' : d.status;
}

const TONE: Record<string, 'success' | 'warning' | 'error' | 'info' | 'manual' | 'muted'> = {
  Present: 'success', Late_Or_Early: 'warning', Incomplete: 'error', Absent: 'error', Leave: 'info', Manual: 'manual', Overtime_Only: 'info',
};
const LEGEND = ['Present', 'Late_Or_Early', 'Incomplete', 'Absent', 'Leave', 'Manual', 'Overtime_Only'];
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

/** Bộ lọc lưới (2026-12-11): theo khoảng ngày (mặc định) hoặc theo kỳ công; khoa/phòng, nhiều nhân viên, từ khóa. */
export interface GridFilter {
  mode: 'range' | 'period';
  periodId?: string;
  from?: string;
  to?: string;
  search: string;
  departmentId: string | null;
  employeeIds: string[];
}

/** Tham số truy vấn /Attendance/Grid (và /Grid/File) theo bộ lọc. */
export function gridParams(f: GridFilter): Record<string, string | string[]> {
  const p: Record<string, string | string[]> = {};
  if (f.mode === 'period' && f.periodId) p.Attendance_Period_ID = f.periodId;
  if (f.mode === 'range' && f.from && f.to) { p.From = f.from; p.To = f.to; }
  if (f.search) p.Search = f.search;
  if (f.departmentId) p.Department_ID = f.departmentId;
  if (f.employeeIds.length) p.Employee_ID = f.employeeIds;
  return p;
}

/** Sẵn sàng truy vấn: kỳ đã chọn, hoặc khoảng ngày đủ hai đầu. */
const ready = (f: GridFilter) => (f.mode === 'period' ? !!f.periodId : !!f.from && !!f.to);

interface SavedGroup { name: string; departmentId: string | null; employeeIds: string[]; search: string }
const savedKey = (userId?: string) => `ems.attendanceGrid.groups.${userId ?? 'anon'}`;
function readGroups(userId?: string): SavedGroup[] {
  try { return JSON.parse(localStorage.getItem(savedKey(userId)) ?? '[]') as SavedGroup[]; } catch { return []; }
}

const PRESETS: Record<string, () => [Dayjs, Dayjs]> = {
  thisWeek: () => [dayjs().startOf('week').add(dayjs().day() === 0 ? -6 : 1, 'day'), dayjs().startOf('week').add(dayjs().day() === 0 ? 0 : 7, 'day')],
  thisMonth: () => [dayjs().startOf('month'), dayjs().endOf('month')],
  lastMonth: () => [dayjs().subtract(1, 'month').startOf('month'), dayjs().subtract(1, 'month').endOf('month')],
};

/**
 * Bảng công dạng lưới kèm thanh lọc (2026-12-11): chọn khoảng ngày (≤ 62 ngày, mặc định tháng này) hoặc kỳ công; khoa/phòng mặc định là khoa của tôi
 * (đổi được); chọn nhiều nhân viên; lưu nhóm người hay xem. Ngày chưa thuộc kỳ đã tính hiện "tạm tính" (*), chỉ để xem.
 */
export function AttendanceGridView({ onOpen }: { onOpen: (attendanceId: string) => void }) {
  const { me } = useAuth();
  const { message } = App.useApp();
  const periods = useAttendancePeriodOptions();
  const [filter, setFilter] = useState<GridFilter>(() => {
    const [from, to] = PRESETS.thisMonth();
    return { mode: 'range', from: toDateOnly(from) ?? undefined, to: toDateOnly(to) ?? undefined, search: '', departmentId: null, employeeIds: [] };
  });
  const set = (patch: Partial<GridFilter>) => setFilter((f) => ({ ...f, ...patch }));
  // Mặc định khoa của tôi – chỉ đặt một lần khi mở trang, người dùng bỏ/đổi được.
  const defaulted = useRef(false);
  const mine = useQuery({ queryKey: ['attendance', 'my-department'], queryFn: () => unwrap(api.GET('/api/v1/Attendance/My_Department')), staleTime: 10 * 60_000 });
  useEffect(() => {
    if (defaulted.current || !mine.data) return;
    defaulted.current = true;
    if (mine.data.departmentId) set({ departmentId: mine.data.departmentId });
  }, [mine.data]);
  const firstPeriod = periods.options[0]?.value;
  useEffect(() => {
    if (filter.mode === 'period' && !filter.periodId && firstPeriod) set({ periodId: String(firstPeriod) });
  }, [filter.mode, filter.periodId, firstPeriod]);

  const [groups, setGroups] = useState<SavedGroup[]>(() => readGroups(me?.userId));
  const [group, setGroup] = useState<string>();
  const [saving, setSaving] = useState(false);
  const [groupName, setGroupName] = useState('');
  const storeGroups = (next: SavedGroup[]) => { setGroups(next); localStorage.setItem(savedKey(me?.userId), JSON.stringify(next)); };
  const range: [Dayjs, Dayjs] | null = filter.from && filter.to ? [dayjs(filter.from), dayjs(filter.to)] : null;

  return (
    <>
      <div className="ems-toolbar">
        <div className="ems-toolbar-filters">
          <Segmented size="small" value={filter.mode} onChange={(v) => set({ mode: v as GridFilter['mode'] })}
            options={[{ value: 'range', label: tx.time.grid.modeRange }, { value: 'period', label: tx.time.grid.modePeriod }]} />
          {filter.mode === 'range' ? (
            <DatePicker.RangePicker
              format="DD/MM/YYYY"
              allowClear={false}
              value={range}
              presets={Object.keys(PRESETS).map((k) => ({ label: tx.time.grid.presets[k], value: PRESETS[k]() }))}
              onChange={(v) => {
                if (!v || !v[0] || !v[1]) return;
                if (v[1].diff(v[0], 'day') + 1 > 62) { void message.warning(tx.time.grid.rangeTooLong); return; }
                set({ from: toDateOnly(v[0]) ?? undefined, to: toDateOnly(v[1]) ?? undefined });
              }}
            />
          ) : (
            <Select showSearch filterOption={filterOption} placeholder={tx.time.period} style={{ width: 180 }} options={periods.options} value={filter.periodId}
              onChange={(v) => set({ periodId: v })} />
          )}
          <div style={{ width: 220 }}>
            <DepartmentSelect allowClear placeholder={tx.time.grid.department} value={filter.departmentId} onChange={(v) => set({ departmentId: v ?? null })} />
          </div>
          <div style={{ minWidth: 260, maxWidth: 420 }}>
            <EmployeeMultiSelect value={filter.employeeIds} onChange={(v) => set({ employeeIds: v })} />
          </div>
          <Input.Search allowClear placeholder={tx.time.grid.search} style={{ width: 220 }} onSearch={(v) => set({ search: v.trim() })} />
          <Space.Compact>
            <Select allowClear placeholder={tx.time.grid.saved} style={{ width: 170 }} value={group}
              options={groups.map((g) => ({ value: g.name, label: g.name }))}
              onChange={(name?: string) => {
                setGroup(name);
                const g = groups.find((x) => x.name === name);
                if (g) set({ departmentId: g.departmentId, employeeIds: g.employeeIds, search: g.search });
              }} />
            <Tooltip title={tx.time.grid.saveGroup}><Button icon={<SaveOutlined />} aria-label={tx.time.grid.saveGroup} onClick={() => setSaving(true)} /></Tooltip>
            {group && (
              <Tooltip title={tx.time.grid.deleteGroup}>
                <Button icon={<DeleteOutlined />} aria-label={tx.time.grid.deleteGroup}
                  onClick={() => { storeGroups(groups.filter((g) => g.name !== group)); setGroup(undefined); }} />
              </Tooltip>
            )}
          </Space.Compact>
          {(filter.departmentId || filter.employeeIds.length > 0 || filter.search) && (
            <Button type="link" onClick={() => { set({ departmentId: null, employeeIds: [], search: '' }); setGroup(undefined); }}>{tx.time.grid.clearFilters}</Button>
          )}
        </div>
        <div className="ems-toolbar-actions">
          {/* Tệp lưới: xlsx/pdf theo thể thức báo cáo, cùng bộ lọc với màn hình (ngày tạm tính có dấu *). */}
          {ready(filter) && <ReportFileButtons path="/api/v1/Attendance/Grid/File" name="bang-cong-luoi" params={gridParams(filter)} />}
        </div>
      </div>
      {ready(filter) ? <AttendanceGrid filter={filter} onOpen={onOpen} /> : <PickPeriodNotice />}
      <Modal open={saving} title={tx.time.grid.saveGroupTitle} okButtonProps={{ disabled: !groupName.trim() }} onCancel={() => setSaving(false)}
        onOk={() => {
          const name = groupName.trim();
          storeGroups([...groups.filter((g) => g.name !== name), { name, departmentId: filter.departmentId, employeeIds: filter.employeeIds, search: filter.search }]);
          setGroup(name); setGroupName(''); setSaving(false);
        }}>
        <Typography.Paragraph type="secondary">{tx.time.grid.saveGroupHint}</Typography.Paragraph>
        <Input autoFocus placeholder={tx.time.grid.groupName} value={groupName} onChange={(e) => setGroupName(e.target.value)} maxLength={80} />
      </Modal>
    </>
  );
}

/**
 * Bảng công dạng lưới (2026-12-11, chỉ hiển thị – FR-TIME-003 không đổi): mỗi dòng một nhân viên, mỗi cột một ngày; ô ghi ký hiệu trạng thái,
 * rê chuột xem ca, giờ vào–ra, muộn/sớm; bấm ô mở chi tiết ngày công (ô tạm tính chỉ xem nhanh). Cuối dòng cộng giờ công, làm thêm và số ngày.
 */
export function AttendanceGrid({ filter, onOpen }: { filter: GridFilter; onOpen: (attendanceId: string) => void }) {
  const { token } = antdTheme.useToken();
  const colors = useToneColors();
  const [page, setPage] = useState({ number: 1, size: 20 });
  const params = gridParams(filter);
  useEffect(() => setPage((p) => ({ ...p, number: 1 })), [JSON.stringify(params)]);
  const q = useQuery({
    queryKey: ['attendance', 'grid', params, page.number, page.size],
    queryFn: () => unwrap(api.GET('/api/v1/Attendance/Grid', {
      params: { query: { ...params, Page_Number: page.number, Page_Size: page.size } },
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
              {day.extraShiftCodes && <div>{tx.time.grid.extraShifts}: {day.extraShiftCodes}</div>}
              {(day.dutyCount ?? 0) > 0 && <div>{tx.time.grid.duty}: {tx.time.grid.dutyValue(day.dutyCount ?? 0, tx.time.minutes(day.dutyMinutes ?? 0))}</div>}
              {key !== 'Manual' && <div>{tx.time.sources.roles.In} {hhmm(day.clockIn?.at)} → {tx.time.sources.roles.Out} {hhmm(day.clockOut?.at)}</div>}
              <div>{tx.time.workedTime}: {tx.time.minutes(day.workedMinutes)}</div>
              {(late > 0 || early > 0) && <div>{tx.time.sources.lateEarlyValue(late, early)}</div>}
              {day.provisional
                ? <div style={{ opacity: 0.8, marginTop: 4 }}><b>{tx.time.grid.provisional}:</b> {tx.time.grid.provisionalHint}</div>
                : <div style={{ opacity: 0.7, marginTop: 4 }}>{tx.time.grid.cellHint}</div>}
            </div>
          );
          return (
            <Tooltip title={tip}>
              <button
                type="button"
                aria-label={`${formatDate(date)} ${tx.time.grid.symbolNames[key] ?? key}${day.extraShiftCodes ? ` + ${day.extraShiftCodes}` : ''}${day.provisional ? ` (${tx.time.grid.provisional})` : ''}`}
                onClick={() => { if (!day.provisional) onOpen(day.id); }}
                style={{
                  width: '100%', minHeight: 30, border: 'none', borderRadius: 6, cursor: day.provisional ? 'help' : 'pointer', fontWeight: 600, fontSize: 12,
                  background: c.bg, color: c.fg, opacity: day.provisional ? 0.75 : 1,
                  outline: day.pendingApproval ? `1px dashed ${token.colorWarning}` : day.provisional ? `1px dotted ${token.colorTextTertiary}` : undefined,
                }}
              >
                {tx.time.grid.symbols[key] ?? '?'}{day.extraShiftCodes ? '+' : ''}{day.provisional ? '*' : ''}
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
      title: tx.time.grid.duty, key: 'duty', fixed: 'right', width: 110, align: 'right',
      render: (_, r) => ((r.dutyCount ?? 0) > 0 ? tx.time.grid.dutyValue(r.dutyCount ?? 0, tx.time.minutes(r.dutyMinutes ?? 0)) : '—'),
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
        scroll={{ x: 200 + days.length * 46 + 460 }}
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
          <Typography.Text style={{ fontSize: 12 }}><b>+</b> {tx.time.grid.extraMark}</Typography.Text>
          {grid?.rows.some((r) => r.days.some((d) => d.provisional)) && (
            <Tooltip title={tx.time.grid.provisionalHint}>
              <Typography.Text style={{ fontSize: 12 }}><b>*</b> {tx.time.grid.provisional}</Typography.Text>
            </Tooltip>
          )}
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
