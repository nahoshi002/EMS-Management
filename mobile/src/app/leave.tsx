import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { StyleSheet, Text, View } from 'react-native';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { DateField, vnTextToDate } from '@/components/DateTimeField';
import { Button, Card, Chip, colors, Empty, ErrorText, Field, IconBubble, Loading, Notice, Screen, StatTile, Tag, type Tone, SearchBox, Muted, ShowMore } from '@/components/ui';
import { addDays, formatDate, formatDateTime, parseVnDate, todayVn, vnDateTime } from '@/lib/dates';
import { vi } from '@/i18n/vi';
import { useSearchList } from '@/lib/listSearch';

const TYPES = ['Annual', 'Sick', 'Unpaid'] as const;
type Leave = Schemas['LeaveRequestListItemDto'];

/** Đơn đã trình vẫn ở trạng thái Nháp trong lúc duyệt (sổ 06) – máy chủ báo bằng pendingApproval / pendingCancellation. */
const shownStatus = (l: { status: string; pendingApproval?: boolean; pendingCancellation?: boolean }) =>
  l.pendingCancellation ? 'Pending_Cancellation' : l.pendingApproval && l.status === 'Draft' ? 'Pending_Approval' : l.status;
const statusTone = (s: string): Tone => (s === 'Approved' ? 'success' : s === 'Rejected' ? 'danger' : s === 'Cancelled' || s === 'Draft' ? 'default' : 'warning');

/** Khoảng nghỉ [đầu ngày bắt đầu, đầu ngày sau ngày kết thúc) theo giờ Việt Nam (NFR-TIME-001). */
export function leaveRange(fromText: string, toText: string): { startAt: string; endAt: string } | null {
  const from = parseVnDate(fromText);
  const to = parseVnDate(toText);
  if (!from || !to || to < from) return null;
  return { startAt: vnDateTime(from, '00:00'), endAt: vnDateTime(addDays(to, 1), '00:00') };
}

const vnText = (iso: string) => formatDate(iso);

/**
 * Đơn nghỉ phép (FR-TIME-004): quỹ phép theo loại, tạo đơn và trình duyệt ngay (chọn nhanh hôm nay / ngày mai), danh sách đơn của tôi;
 * hủy đơn: đơn nháp hủy ngay, đơn đã duyệt → trình quy trình hủy (máy chủ quyết định, cần quyền hủy).
 */
export default function LeaveScreen() {
  const { me, can } = useAuth();
  const queryClient = useQueryClient();
  const employeeId = me?.employeeId ?? '';
  const today = todayVn();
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
    queryFn: () => unwrap(api.GET('/api/v1/Leave_Request', { params: { query: { Employee_ID: employeeId, Page_Size: 200, Sort_By: '-startAt' } } })),
    enabled: !!employeeId && can(P.leave.read),
  });
  // Tìm + "Xem thêm" đồng nhất (2026-11-28): tìm cả tên loại nghỉ, trạng thái tiếng Việt.
  const history = useSearchList(mine.data?.items, { text: (l) => `${vi.leave.types[l.type] ?? ''} ${vi.leave.statuses[shownStatus(l)] ?? ''}` });
  const refresh = async (text: string) => {
    setMessage(text);
    await queryClient.invalidateQueries({ queryKey: ['myLeaves'] });
    await queryClient.invalidateQueries({ queryKey: ['leaveBalance'] });
  };
  const create = useMutation({
    mutationFn: async (range: { startAt: string; endAt: string }) => {
      const created = await unwrap(api.POST('/api/v1/Leave_Request', { body: { employeeId, type, ...range, reason: reason.trim() || null } }));
      if (can(P.leave.submit)) await unwrap(api.POST('/api/v1/Leave_Request/{id}/Submit', { params: { path: { id: created.id } } }));
      return created;
    },
    onSuccess: async () => {
      setFrom('');
      setTo('');
      setReason('');
      await refresh(vi.leave.created);
    },
  });
  const cancel = useMutation({
    mutationFn: (l: Leave) => unwrap(api.POST('/api/v1/Leave_Request/{id}/Cancel', { params: { path: { id: l.id } }, headers: ifMatch(l.rowVersion) })),
    onSuccess: (_, l) => void refresh(l.status === 'Approved' ? vi.leave.cancelSubmitted : vi.leave.cancelled),
  });
  const submit = () => {
    const range = leaveRange(from, to);
    setInvalid(!range);
    if (range) create.mutate(range);
  };
  const quick = (fromIso: string, toIso: string) => { setFrom(vnText(fromIso)); setTo(vnText(toIso)); setInvalid(false); };
  const balances = (Array.isArray(balance.data) ? balance.data : []).filter((b) => b.entitlement > 0 || b.used > 0 || b.type === 'Annual');

  if (!employeeId) return <Screen><Notice tone="primary" text={vi.me.noEmployee} /></Screen>;
  return (
    <Screen refreshing={mine.isFetching} onRefresh={() => { void mine.refetch(); void balance.refetch(); }}>
      {balances.length > 0 && (
        <View style={styles.tiles}>
          {balances.map((b) => (
            <StatTile key={b.type} value={`${b.remaining}`} label={vi.leave.balanceTile(vi.leave.types[b.type] ?? b.type, b.entitlement)}
              tone={b.remaining <= 0 ? 'warning' : 'success'} note={b.pending > 0 ? vi.leave.pendingDays(b.pending) : undefined} />
          ))}
        </View>
      )}
      <Notice tone="success" text={message} />
      <ErrorText error={cancel.error} />

      {can(P.leave.create) && (
        <Card title={vi.leave.new} icon="add-circle">
          <Text style={styles.label}>{vi.leave.type}</Text>
          <View style={styles.chips}>
            {TYPES.map((t) => <Chip key={t} label={vi.leave.types[t]} selected={type === t} onPress={() => setType(t)} />)}
          </View>
          <Text style={styles.label}>{vi.leave.quick}</Text>
          <View style={styles.chips}>
            <Chip label={vi.leave.today} onPress={() => quick(today, today)} selected={from === vnText(today) && to === vnText(today)} />
            <Chip label={vi.leave.tomorrow} onPress={() => quick(addDays(today, 1), addDays(today, 1))}
              selected={from === vnText(addDays(today, 1)) && to === vnText(addDays(today, 1))} />
            <Chip label={vi.leave.twoDays} onPress={() => quick(addDays(today, 1), addDays(today, 2))}
              selected={from === vnText(addDays(today, 1)) && to === vnText(addDays(today, 2))} />
          </View>
          <View style={styles.dates}>
            <View style={{ flex: 1 }}><DateField testID="leave-from" label={vi.leave.from} value={from} onChange={(v) => { setFrom(v); if (!to || (vnTextToDate(to) ?? 0) < (vnTextToDate(v) ?? 0)) setTo(v); }} /></View>
            <View style={{ flex: 1 }}><DateField testID="leave-to" label={vi.leave.to} value={to} onChange={setTo} /></View>
          </View>
          <Field label={vi.leave.reason} value={reason} onChangeText={setReason} multiline />
          {invalid && <Notice tone="danger" text={vi.leave.invalidDate} />}
          <ErrorText error={create.error} />
          <Button title={vi.leave.submitNow} icon="send" variant="primary" onPress={submit} loading={create.isPending} />
        </Card>
      )}

      <Card title={vi.leave.mine} icon="list">
        {mine.isLoading && <Loading />}
        <ErrorText error={mine.error} />
        {mine.data?.items.length === 0 && <Empty text={vi.leave.none} icon="calendar-clear-outline" />}
        {history.all > 0 && <SearchBox testID="leave-search" value={history.search} onChangeText={history.setSearch} count={{ shown: history.total, total: history.all }} />}
        {history.all > 0 && history.total === 0 && <Muted>{vi.common.noMatch}</Muted>}
        {history.visible.map((l) => {
          const st = shownStatus(l);
          const cancellable = can(P.leave.cancel) && ((l.status === 'Draft' && !l.pendingApproval) || (l.status === 'Approved' && !l.pendingCancellation));
          return (
            <View key={l.id} style={styles.item}>
              <IconBubble name={l.type === 'Sick' ? 'medkit' : 'calendar'} tone={statusTone(st)} />
              <View style={{ flex: 1, gap: 2 }}>
                <View style={styles.itemHead}>
                  <Text style={styles.itemTitle}>{vi.leave.types[l.type] ?? l.type}</Text>
                  <Tag text={vi.leave.statuses[st] ?? l.status} tone={statusTone(st)} />
                </View>
                <Text style={styles.sub}>{`${formatDateTime(l.startAt)} → ${formatDateTime(l.endAt)}`}</Text>
                {l.reason ? <Text style={styles.sub}>{l.reason}</Text> : null}
                {cancellable && (
                  <View style={{ alignSelf: 'flex-start', marginTop: 4 }}>
                    <Button small icon="close-circle-outline" title={l.status === 'Approved' ? vi.leave.requestCancel : vi.leave.cancel}
                      onPress={() => cancel.mutate(l)} loading={cancel.isPending && cancel.variables?.id === l.id} />
                  </View>
                )}
              </View>
            </View>
          );
        })}
        <ShowMore remaining={history.remaining} onPress={history.more} />
      </Card>
    </Screen>
  );
}

const styles = StyleSheet.create({
  tiles: { flexDirection: 'row', gap: 10 },
  label: { fontSize: 14, fontWeight: '600', color: colors.text },
  chips: { flexDirection: 'row', flexWrap: 'wrap', gap: 8 },
  dates: { flexDirection: 'row', gap: 10 },
  item: { flexDirection: 'row', gap: 12, paddingVertical: 10, borderBottomWidth: StyleSheet.hairlineWidth, borderBottomColor: colors.border },
  itemHead: { flexDirection: 'row', alignItems: 'center', justifyContent: 'space-between', gap: 8 },
  itemTitle: { fontSize: 15, fontWeight: '600', color: colors.text },
  sub: { fontSize: 13, color: colors.muted },
});
