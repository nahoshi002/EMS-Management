import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { router, useLocalSearchParams } from 'expo-router';
import { useMemo, useState } from 'react';
import { StyleSheet, Text, View } from 'react-native';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { Button, ButtonRow, Card, Chip, colors, Empty, ErrorText, Field, InfoLine, Loading, Notice, Row, Screen, Tag, SearchBox, Muted, ShowMore } from '@/components/ui';
import { formatDate, weekday } from '@/lib/dates';
import { useMyShifts, useShiftNames } from '@/lib/shifts';
import { tx } from '@/i18n';
import { usePullRefresh, useSearchList } from '@/lib/listSearch';
import { approvalTone } from '@/lib/tones';
import { themedStyles } from '@/lib/theme';

type Swap = Schemas['ShiftSwapViewDto'];
type Shift = Schemas['ShiftAssignmentDto'];
type Kind = 'Cover' | 'Swap';

const statusTone = approvalTone;
const shiftText = (x?: Schemas['SwapShiftInfoDto'] | null) => (x ? `${formatDate(x.workDate)} · ${x.shiftCode}` : '');

/**
 * Đổi ca / nhờ làm thay (chốt 2026-11-14, giống web /time/swaps): chọn ca của tôi → đồng nghiệp (máy chủ gợi ý người đủ điều kiện) → lý do;
 * đồng nghiệp đồng ý trên app → trưởng khoa duyệt qua quy trình → lịch làm việc cập nhật. Người đề nghị hủy được khi chưa xong.
 */
export default function SwapsScreen() {
  const { me, can } = useAuth();
  const queryClient = useQueryClient();
  const params = useLocalSearchParams<{ shift?: string }>();
  const [selectedId, setSelectedId] = useState<string | null>(params.shift ?? null);
  const [message, setMessage] = useState<string | null>(null);

  const swaps = useQuery({ queryKey: ['mySwaps'], queryFn: () => unwrap(api.GET('/api/v1/Shift_Swap_Request/Mine')), enabled: can(P.shiftSwap.create) });
  // Lịch ca dùng chung với Trang chủ / Chấm công (một truy vấn) – đổi được các ca từ ngày mai.
  const upcoming = useMyShifts(me?.employeeId);
  const today = upcoming.today;
  const shifts = useMemo(() => (upcoming.data ?? []).filter((s) => s.status === 'Planned' && s.workDate > today), [upcoming.data, today]);
  const shiftName = useShiftNames(shifts.length > 0);
  const selected = shifts.find((s) => s.id === selectedId) ?? null;
  // Mọi hook phải gọi trước lệnh return sớm bên dưới (L1, 2026-11-29: trước đây useSearchList nằm sau return → app văng khi `me` thành null).
  const toAnswer = useMemo(() => (swaps.data ?? []).filter((s) => s.iAmCounterpart && s.request.status === 'Pending_Counterpart'), [swaps.data]);
  const others = useMemo(() => (swaps.data ?? []).filter((s) => !toAnswer.includes(s)), [swaps.data, toAnswer]);
  const history = useSearchList(others, { text: (s) => `${tx.swaps.types[s.request.type] ?? ''} ${tx.swaps.statuses[s.request.status] ?? ''}` });
  const pull = usePullRefresh(swaps.refetch, upcoming.refetch);

  const refresh = async (text: string) => {
    setMessage(text);
    await Promise.all([
      queryClient.invalidateQueries({ queryKey: ['mySwaps'] }),
      queryClient.invalidateQueries({ queryKey: ['myShifts'] }),
      queryClient.invalidateQueries({ queryKey: ['dashboard'] }),
    ]);
  };
  const respond = useMutation({
    mutationFn: ({ s, accept }: { s: Swap; accept: boolean }) =>
      unwrap(api.POST('/api/v1/Shift_Swap_Request/{id}/Respond', { params: { path: { id: s.request.id } }, headers: ifMatch(s.request.rowVersion), body: { accept } })),
    onSuccess: (_, { accept }) => void refresh(accept ? tx.swaps.accepted : tx.swaps.declined),
  });
  const cancel = useMutation({
    mutationFn: (s: Swap) => unwrap(api.POST('/api/v1/Shift_Swap_Request/{id}/Cancel', { params: { path: { id: s.request.id } }, headers: ifMatch(s.request.rowVersion) })),
    onSuccess: () => void refresh(tx.swaps.cancelled),
  });

  if (!me?.employeeId) return <Screen><Notice tone="primary" text={tx.me.noEmployee} /></Screen>;

  return (
    <Screen {...pull}>
      <Notice tone="success" text={message} />
      <ErrorText error={respond.error ?? cancel.error} />

      {toAnswer.length > 0 && (
        <Card title={tx.swaps.toAnswer} icon="mail-unread" right={<Tag text={String(toAnswer.length)} tone="warning" />}>
          {toAnswer.map((s) => (
            <View key={s.request.id} style={styles.item} testID={`swap-${s.request.id}`}>
              <Text style={styles.itemTitle}>{tx.swaps.askedBy(s.requesterName, tx.swaps.types[s.request.type] ?? s.request.type)}</Text>
              <InfoLine label={tx.swaps.theirShift} value={shiftText(s.requesterShift)} />
              {s.counterpartShift && <InfoLine label={tx.swaps.yourShift} value={shiftText(s.counterpartShift)} />}
              <InfoLine label={tx.swaps.reason} value={s.request.reason} />
              <ButtonRow>
                <View style={{ flex: 1 }}><Button title={tx.swaps.accept} icon="checkmark" variant="success" loading={respond.isPending} onPress={() => respond.mutate({ s, accept: true })} /></View>
                <View style={{ flex: 1 }}><Button title={tx.swaps.decline} icon="close" variant="danger" disabled={respond.isPending} onPress={() => respond.mutate({ s, accept: false })} /></View>
              </ButtonRow>
            </View>
          ))}
        </Card>
      )}

      <Card title={tx.swaps.newRequest} icon="swap-horizontal">
        {upcoming.isLoading && <Loading />}
        <ErrorText error={upcoming.error} />
        {!upcoming.isLoading && shifts.length === 0 && <Empty text={tx.swaps.noShifts} icon="calendar-clear-outline" />}
        {shifts.length > 0 && !selected && (
          <>
            <Text style={styles.hint}>{tx.swaps.pickShift}</Text>
            {shifts.slice(0, 20).map((s, i) => (
              <Row key={s.id} icon="calendar" title={`${weekday(s.workDate)} ${formatDate(s.workDate)}`} subtitle={shiftName(s.workShiftId) || undefined}
                onPress={() => setSelectedId(s.id)} last={i === Math.min(shifts.length, 20) - 1} />
            ))}
          </>
        )}
        {selected && (
          <SwapForm shift={selected} label={`${weekday(selected.workDate)} ${formatDate(selected.workDate)} ${shiftName(selected.workShiftId)}`.trim()}
            onCancel={() => { setSelectedId(null); router.setParams({ shift: undefined }); }}
            onDone={() => { setSelectedId(null); void refresh(tx.swaps.created); }} />
        )}
      </Card>

      <Card title={tx.swaps.history} icon="list">
        {swaps.isLoading && <Loading />}
        <ErrorText error={swaps.error} />
        {!swaps.isLoading && others.length === 0 && <Empty text={tx.swaps.none} />}
        {history.all > 0 && <SearchBox testID="swap-search" value={history.search} onChangeText={history.setSearch} count={{ shown: history.total, total: history.all }} />}
        {history.all > 0 && history.total === 0 && <Muted>{tx.common.noMatch}</Muted>}
        {history.visible.map((s) => {
          const canCancel = s.iAmRequester && (s.request.status === 'Pending_Counterpart' || s.request.status === 'Pending_Approval');
          return (
            <View key={s.request.id} style={styles.item}>
              <View style={styles.itemHead}>
                <Text style={[styles.itemTitle, { flex: 1 }]}>
                  {s.iAmRequester ? tx.swaps.toColleague(tx.swaps.types[s.request.type] ?? s.request.type, s.counterpartName)
                    : tx.swaps.askedBy(s.requesterName, tx.swaps.types[s.request.type] ?? s.request.type)}
                </Text>
                <Tag text={tx.swaps.statuses[s.request.status] ?? s.request.status} tone={statusTone(s.request.status)} />
              </View>
              <Text style={styles.hint}>{[shiftText(s.requesterShift), s.counterpartShift ? `⇄ ${shiftText(s.counterpartShift)}` : null].filter(Boolean).join(' ')}</Text>
              {canCancel && <Button small title={tx.swaps.cancel} icon="close-circle-outline" onPress={() => cancel.mutate(s)} loading={cancel.isPending && cancel.variables === s} />}
            </View>
          );
        })}
        <ShowMore remaining={history.remaining} onPress={history.more} />
      </Card>
    </Screen>
  );
}

function SwapForm({ shift, label, onCancel, onDone }: { shift: Shift; label: string; onCancel: () => void; onDone: () => void }) {
  const [kind, setKind] = useState<Kind>('Cover');
  const [colleague, setColleague] = useState<string | null>(null);
  const [theirShift, setTheirShift] = useState<string | null>(null);
  const [reason, setReason] = useState('');
  const candidates = useQuery({
    queryKey: ['swapCandidates', shift.id],
    queryFn: () => unwrap(api.GET('/api/v1/Shift_Swap_Request/Candidates', { params: { query: { Shift_Assignment_ID: shift.id } } })),
  });
  const create = useMutation({
    mutationFn: () => unwrap(api.POST('/api/v1/Shift_Swap_Request', {
      body: { type: kind, shiftAssignmentId: shift.id, counterpartEmployeeId: colleague!, counterpartAssignmentId: kind === 'Swap' ? theirShift : null, reason: reason.trim() },
    })),
    onSuccess: onDone,
  });
  const person = candidates.data?.find((c) => c.employeeId === colleague);
  const valid = !!colleague && reason.trim() !== '' && (kind === 'Cover' || !!theirShift);
  return (
    <View style={{ gap: 12 }}>
      <InfoLine label={tx.swaps.myShift} value={label} strong />
      <Text style={styles.label}>{tx.swaps.type}</Text>
      <View style={styles.chips}>
        {(['Cover', 'Swap'] as Kind[]).map((k) => <Chip key={k} label={tx.swaps.types[k]} selected={kind === k} onPress={() => { setKind(k); setTheirShift(null); }} />)}
      </View>
      <Text style={styles.label}>{tx.swaps.colleague}</Text>
      {candidates.isLoading && <Loading />}
      <ErrorText error={candidates.error} />
      {!candidates.isLoading && (candidates.data?.length ?? 0) === 0 && <Empty text={tx.swaps.noCandidates} icon="people-outline" />}
      <View style={styles.chips}>
        {candidates.data?.map((c) => (
          <Chip key={c.employeeId} label={`${c.code} · ${c.name}`} selected={colleague === c.employeeId} onPress={() => { setColleague(c.employeeId); setTheirShift(null); }} />
        ))}
      </View>
      {kind === 'Swap' && person && (
        <>
          <Text style={styles.label}>{tx.swaps.theirShift}</Text>
          {person.shifts.length === 0 ? <Notice tone="warning" text={tx.swaps.noTheirShifts} /> : (
            <View style={styles.chips}>
              {person.shifts.map((x) => <Chip key={x.assignmentId} label={shiftText(x)} selected={theirShift === x.assignmentId} onPress={() => setTheirShift(x.assignmentId)} />)}
            </View>
          )}
        </>
      )}
      <Field label={tx.swaps.reason} value={reason} onChangeText={setReason} multiline />
      <ErrorText error={create.error} />
      <ButtonRow>
        <View style={{ flex: 1 }}><Button title={tx.common.cancel} onPress={onCancel} /></View>
        <View style={{ flex: 2 }}><Button title={tx.swaps.send} icon="send" variant="primary" disabled={!valid} loading={create.isPending} onPress={() => create.mutate()} /></View>
      </ButtonRow>
    </View>
  );
}

const styles = themedStyles(() => ({
  item: { gap: 6, paddingVertical: 10, borderBottomWidth: StyleSheet.hairlineWidth, borderBottomColor: colors.border },
  itemHead: { flexDirection: 'row', alignItems: 'center', gap: 8 },
  itemTitle: { fontSize: 15, fontWeight: '600', color: colors.text },
  hint: { fontSize: 13, color: colors.muted },
  label: { fontSize: 14, fontWeight: '600', color: colors.text },
  chips: { flexDirection: 'row', flexWrap: 'wrap', gap: 8 },
}));
