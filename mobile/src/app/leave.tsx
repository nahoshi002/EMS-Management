import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { View } from 'react-native';
import { api, unwrap } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { Button, Card, Empty, ErrorText, Field, Loading, Muted, Notice, Row, Screen, Tag } from '@/components/ui';
import { addDays, formatDateTime, parseVnDate, vnDateTime } from '@/lib/dates';
import { vi } from '@/i18n/vi';

const TYPES = ['Annual', 'Sick', 'Unpaid'] as const;

/** Đơn đã trình vẫn ở trạng thái Nháp trong lúc duyệt (sổ 06) – máy chủ báo bằng pendingApproval / pendingCancellation. */
const shownStatus = (l: { status: string; pendingApproval?: boolean; pendingCancellation?: boolean }) =>
  l.pendingCancellation ? 'Pending_Cancellation' : l.pendingApproval && l.status === 'Draft' ? 'Pending_Approval' : l.status;

/** Khoảng nghỉ [đầu ngày bắt đầu, đầu ngày sau ngày kết thúc) theo giờ Việt Nam (NFR-TIME-001). */
export function leaveRange(fromText: string, toText: string): { startAt: string; endAt: string } | null {
  const from = parseVnDate(fromText);
  const to = parseVnDate(toText);
  if (!from || !to || to < from) return null;
  return { startAt: vnDateTime(from, '00:00'), endAt: vnDateTime(addDays(to, 1), '00:00') };
}

/** Đơn nghỉ phép (FR-TIME-004): xem quỹ phép, tạo đơn và trình duyệt ngay, danh sách đơn của tôi. */
export default function LeaveScreen() {
  const { me, can } = useAuth();
  const queryClient = useQueryClient();
  const employeeId = me?.employeeId ?? '';
  const [type, setType] = useState<(typeof TYPES)[number]>('Annual');
  const [from, setFrom] = useState('');
  const [to, setTo] = useState('');
  const [reason, setReason] = useState('');
  const [invalid, setInvalid] = useState(false);
  const [message, setMessage] = useState<string | null>(null);

  const balance = useQuery({
    queryKey: ['leaveBalance', employeeId],
    queryFn: () => unwrap(api.GET('/api/v1/Leave_Request/Balance', { params: { query: { Employee_ID: employeeId } } })),
    enabled: !!employeeId && can(P.leave.read),
  });
  const mine = useQuery({
    queryKey: ['myLeaves', employeeId],
    queryFn: () => unwrap(api.GET('/api/v1/Leave_Request', { params: { query: { Employee_ID: employeeId, Page_Size: 20, Sort_By: '-startAt' } } })),
    enabled: !!employeeId && can(P.leave.read),
  });
  const create = useMutation({
    mutationFn: async (range: { startAt: string; endAt: string }) => {
      const created = await unwrap(api.POST('/api/v1/Leave_Request', { body: { employeeId, type, ...range, reason: reason.trim() || null } }));
      if (can(P.leave.submit)) await unwrap(api.POST('/api/v1/Leave_Request/{id}/Submit', { params: { path: { id: created.id } } }));
      return created;
    },
    onSuccess: async () => {
      setMessage(vi.leave.created);
      setFrom('');
      setTo('');
      setReason('');
      await queryClient.invalidateQueries({ queryKey: ['myLeaves'] });
      await queryClient.invalidateQueries({ queryKey: ['leaveBalance'] });
    },
  });
  const submit = () => {
    const range = leaveRange(from, to);
    setInvalid(!range);
    if (range) create.mutate(range);
  };
  const annual = balance.data?.find?.((b) => b.type === 'Annual');

  if (!employeeId) return <Screen><Muted>{vi.me.noEmployee}</Muted></Screen>;
  return (
    <Screen refreshing={mine.isFetching} onRefresh={() => { void mine.refetch(); void balance.refetch(); }}>
      {annual && <Notice tone="success" text={vi.leave.balance(annual.remaining, annual.entitlement)} />}
      <Notice tone="success" text={message} />
      {can(P.leave.create) && (
        <Card title={vi.leave.new}>
          <Muted>{vi.leave.type}</Muted>
          <View style={{ flexDirection: 'row', gap: 8 }}>
            {TYPES.map((t) => (
              <View key={t} style={{ flex: 1 }}>
                <Button title={vi.leave.types[t]} variant={type === t ? 'primary' : 'default'} onPress={() => setType(t)} />
              </View>
            ))}
          </View>
          <Field label={vi.leave.from} value={from} onChangeText={setFrom} keyboardType="numbers-and-punctuation" placeholder="20/11/2026" />
          <Field label={vi.leave.to} value={to} onChangeText={setTo} keyboardType="numbers-and-punctuation" placeholder="21/11/2026" />
          <Field label={vi.leave.reason} value={reason} onChangeText={setReason} multiline />
          {invalid && <Notice tone="danger" text={vi.leave.invalidDate} />}
          <ErrorText error={create.error} />
          <Button title={vi.leave.submitNow} variant="primary" onPress={submit} loading={create.isPending} />
        </Card>
      )}
      <Card title={vi.leave.mine}>
        {mine.isLoading && <Loading />}
        <ErrorText error={mine.error} />
        {mine.data?.items.length === 0 && <Empty text={vi.common.empty} />}
        {mine.data?.items.map((l) => (
          <Row key={l.id} title={vi.leave.types[l.type] ?? l.type} subtitle={`${formatDateTime(l.startAt)} → ${formatDateTime(l.endAt)}`}
            right={<Tag text={vi.leave.statuses[shownStatus(l)] ?? l.status} tone={shownStatus(l) === 'Approved' ? 'success' : l.status === 'Rejected' ? 'danger' : 'warning'} />} />
        ))}
      </Card>
    </Screen>
  );
}
