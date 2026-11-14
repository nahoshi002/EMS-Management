import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Alert, View } from 'react-native';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { ApiError, errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { Button, Card, Empty, ErrorText, Field, Loading, Notice, Row, Screen, Tag } from '@/components/ui';
import { formatDateTime, formatTime, isTime, parseVnDate, todayVn, vnDateTime } from '@/lib/dates';
import { vi } from '@/i18n/vi';

type Booking = Schemas['MyEquipmentBookingDto'];
type Equipment = Schemas['EquipmentDto'];

/** Lỗi 409 "chưa đủ điều kiện" (SQ06) kèm lý do đánh giá → câu dễ đọc. */
export function eligibilityMessage(error: unknown): string {
  if (error instanceof ApiError && error.status === 409) {
    const reasons = (error.problem.eligibility as { reasons?: { message?: string }[] } | undefined)?.reasons ?? [];
    const lines = reasons.map((r) => r.message).filter(Boolean);
    if (lines.length > 0) return `${vi.equipment.notEligible} ${lines.join('; ')}`;
  }
  return errorMessage(error);
}

/** Thiết bị (KT-05): lịch đặt của tôi (bắt đầu – kiểm tra điều kiện lại, kết thúc, hủy), tìm thiết bị để đặt lịch hoặc báo hỏng. */
export default function EquipmentScreen() {
  const { can } = useAuth();
  const queryClient = useQueryClient();
  const [message, setMessage] = useState<{ text: string; tone: 'success' | 'danger' } | null>(null);
  const [search, setSearch] = useState('');
  const [selected, setSelected] = useState<Equipment | null>(null);
  const mine = useQuery({ queryKey: ['myBookings'], queryFn: () => unwrap(api.GET('/api/v1/Equipment_Booking/Mine')) });
  const found = useQuery({
    queryKey: ['equipmentSearch', search.trim()],
    queryFn: () => unwrap(api.GET('/api/v1/Equipment', { params: { query: { Search: search.trim(), Page_Size: 20 } } })),
    enabled: search.trim().length >= 2 && can(P.equipment.read),
  });

  const done = (text: string) => {
    setMessage({ text, tone: 'success' });
    void queryClient.invalidateQueries({ queryKey: ['myBookings'] });
  };
  const fail = (error: unknown) => setMessage({ text: eligibilityMessage(error), tone: 'danger' });

  const act = useMutation({
    mutationFn: ({ b, action }: { b: Booking; action: 'Start' | 'Complete' | 'Cancel' }) => {
      const opts = { params: { path: { id: b.booking.id } }, headers: ifMatch(b.booking.rowVersion) };
      return action === 'Start' ? unwrap(api.POST('/api/v1/Equipment_Booking/{id}/Start', opts))
        : action === 'Complete' ? unwrap(api.POST('/api/v1/Equipment_Booking/{id}/Complete', opts))
          : unwrap(api.POST('/api/v1/Equipment_Booking/{id}/Cancel', opts));
    },
    onSuccess: (_, { action }) => done(action === 'Start' ? vi.equipment.started : action === 'Complete' ? vi.equipment.completed : vi.common.done),
    onError: fail,
  });
  const fault = useMutation({
    mutationFn: (e: Equipment) =>
      unwrap(api.POST('/api/v1/Equipment/{id}/Maintenance_Requests', { params: { path: { id: e.id } }, body: { type: 'Breakdown', dueDate: null } })),
    onSuccess: () => {
      setMessage({ text: vi.equipment.faultReported, tone: 'success' });
      void queryClient.invalidateQueries({ queryKey: ['equipmentSearch'] });
    },
    onError: fail,
  });

  return (
    <Screen refreshing={mine.isFetching} onRefresh={() => void mine.refetch()}>
      <Notice text={message?.text ?? null} tone={message?.tone ?? 'success'} />
      <Card title={vi.equipment.myBookings}>
        {mine.isLoading && <Loading />}
        <ErrorText error={mine.error} />
        {mine.data?.length === 0 && <Empty text={vi.equipment.noBookings} />}
        {mine.data?.map((b) => (
          <View key={b.booking.id} testID={`booking-${b.booking.id}`}>
            <Row title={`${b.equipmentCode} – ${b.equipmentName}`} subtitle={`${formatDateTime(b.booking.startAt)} → ${formatTime(b.booking.endAt)}`}
              right={<Tag text={vi.equipment.statuses[b.booking.status] ?? b.booking.status} tone={b.booking.status === 'In_Use' ? 'success' : 'default'} />} />
            <View style={{ flexDirection: 'row', gap: 8 }}>
              {b.booking.status === 'Booked' && (
                <>
                  <View style={{ flex: 1 }}><Button title={vi.equipment.start} variant="primary" onPress={() => act.mutate({ b, action: 'Start' })} loading={act.isPending} /></View>
                  <View style={{ flex: 1 }}><Button title={vi.equipment.cancelBooking} onPress={() => act.mutate({ b, action: 'Cancel' })} disabled={act.isPending} /></View>
                </>
              )}
              {b.booking.status === 'In_Use' && (
                <View style={{ flex: 1 }}><Button title={vi.equipment.complete} variant="primary" onPress={() => act.mutate({ b, action: 'Complete' })} loading={act.isPending} /></View>
              )}
            </View>
          </View>
        ))}
      </Card>
      {can(P.equipment.read) && (
        <Card title={vi.equipment.title}>
          <Field label={vi.equipment.search} value={search} onChangeText={setSearch} autoCorrect={false} />
          {found.isFetching && <Loading />}
          <ErrorText error={found.error} />
          {found.data?.items.map((e) => (
            <View key={e.id}>
              <Row title={`${e.code} – ${e.name}`} subtitle={e.model ?? undefined}
                right={<Tag text={vi.equipment.technical[e.technicalStatus] ?? e.technicalStatus} tone={e.technicalStatus === 'Operational' ? 'success' : 'danger'} />} />
              <View style={{ flexDirection: 'row', gap: 8 }}>
                {can(P.booking.create) && <View style={{ flex: 1 }}><Button title={vi.equipment.book} onPress={() => setSelected(e)} /></View>}
                {can(P.maintenance.create) && (
                  <View style={{ flex: 1 }}>
                    <Button title={vi.equipment.reportFault} variant="danger" loading={fault.isPending && fault.variables?.id === e.id}
                      onPress={() => Alert.alert(vi.equipment.reportFault, vi.equipment.confirmFault(e.name), [
                        { text: vi.common.cancel, style: 'cancel' },
                        { text: vi.common.confirm, style: 'destructive', onPress: () => fault.mutate(e) },
                      ])} />
                  </View>
                )}
              </View>
              {selected?.id === e.id && <BookingForm equipment={e} onDone={() => { setSelected(null); done(vi.equipment.booked); }} onError={fail} />}
            </View>
          ))}
        </Card>
      )}
    </Screen>
  );
}

function BookingForm({ equipment, onDone, onError }: { equipment: Equipment; onDone: () => void; onError: (e: unknown) => void }) {
  const [date, setDate] = useState(() => { const [y, m, d] = todayVn().split('-'); return `${d}/${m}/${y}`; });
  const [from, setFrom] = useState('08:00');
  const [to, setTo] = useState('10:00');
  const [invalid, setInvalid] = useState(false);
  const book = useMutation({
    mutationFn: (body: Schemas['CreateEquipmentBookingRequest']) => unwrap(api.POST('/api/v1/Equipment_Booking', { body })),
    onSuccess: onDone,
    onError,
  });
  const submit = () => {
    const day = parseVnDate(date);
    if (!day || !isTime(from) || !isTime(to) || to <= from) return setInvalid(true);
    setInvalid(false);
    book.mutate({ equipmentId: equipment.id, startAt: vnDateTime(day, from), endAt: vnDateTime(day, to) });
  };
  return (
    <Card title={vi.equipment.bookTitle(equipment.name)}>
      <Field label={vi.equipment.date} value={date} onChangeText={setDate} keyboardType="numbers-and-punctuation" />
      <Field label={vi.equipment.from} value={from} onChangeText={setFrom} keyboardType="numbers-and-punctuation" />
      <Field label={vi.equipment.to} value={to} onChangeText={setTo} keyboardType="numbers-and-punctuation" />
      {invalid && <Notice tone="danger" text={vi.equipment.invalidTime} />}
      <Button title={vi.equipment.book} variant="primary" onPress={submit} loading={book.isPending} />
    </Card>
  );
}
