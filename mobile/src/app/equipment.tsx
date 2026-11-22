import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { StyleSheet, Text, View } from 'react-native';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { ApiError, errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { Button, ButtonRow, Card, Chip, colors, Empty, ErrorText, Field, IconBubble, Loading, Notice, Screen, Tag, type Tone } from '@/components/ui';
import { addDays, formatDate, formatDateTime, formatTime, isTime, parseVnDate, todayVn, vnDateTime } from '@/lib/dates';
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

const bookingTone = (s: string): Tone => (s === 'In_Use' ? 'success' : s === 'Booked' ? 'primary' : 'default');
const technicalTone = (s: string): Tone => (s === 'Operational' ? 'success' : s === 'Under_Maintenance' ? 'warning' : 'danger');

/** Thiết bị (KT-05): lịch đặt của tôi (bắt đầu – kiểm tra điều kiện lại, kết thúc, hủy), tìm thiết bị để đặt lịch hoặc báo hỏng (hỏi lại trước khi báo). */
export default function EquipmentScreen() {
  const { can } = useAuth();
  const queryClient = useQueryClient();
  const [message, setMessage] = useState<{ text: string; tone: 'success' | 'danger' } | null>(null);
  const [search, setSearch] = useState('');
  const [selected, setSelected] = useState<{ id: string; action: 'book' | 'fault' } | null>(null);
  const mine = useQuery({ queryKey: ['myBookings'], queryFn: () => unwrap(api.GET('/api/v1/Equipment_Booking/Mine')) });
  const found = useQuery({
    queryKey: ['equipmentSearch', search.trim()],
    queryFn: () => unwrap(api.GET('/api/v1/Equipment', { params: { query: { Search: search.trim(), Page_Size: 20 } } })),
    enabled: search.trim().length >= 2 && can(P.equipment.read),
  });

  const done = (text: string) => {
    setMessage({ text, tone: 'success' });
    setSelected(null);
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
    onSuccess: (_, { action }) => done(action === 'Start' ? vi.equipment.started : action === 'Complete' ? vi.equipment.completed : vi.equipment.cancelled),
    onError: fail,
  });
  const fault = useMutation({
    mutationFn: (e: Equipment) =>
      unwrap(api.POST('/api/v1/Equipment/{id}/Maintenance_Requests', { params: { path: { id: e.id } }, body: { type: 'Breakdown', dueDate: null } })),
    onSuccess: () => {
      done(vi.equipment.faultReported);
      void queryClient.invalidateQueries({ queryKey: ['equipmentSearch'] });
    },
    onError: fail,
  });
  const active = (mine.data ?? []).filter((b) => b.booking.status === 'Booked' || b.booking.status === 'In_Use');
  const past = (mine.data ?? []).filter((b) => !active.includes(b)).slice(0, 5);

  return (
    <Screen refreshing={mine.isFetching} onRefresh={() => void mine.refetch()}>
      <Notice text={message?.text ?? null} tone={message?.tone ?? 'success'} />
      <Card title={vi.equipment.myBookings} icon="calendar">
        {mine.isLoading && <Loading />}
        <ErrorText error={mine.error} />
        {!mine.isLoading && active.length === 0 && <Empty text={vi.equipment.noBookings} icon="calendar-clear-outline" />}
        {active.map((b) => (
          <View key={b.booking.id} testID={`booking-${b.booking.id}`} style={styles.item}>
            <View style={styles.head}>
              <IconBubble name="medkit" tone={bookingTone(b.booking.status)} />
              <View style={{ flex: 1 }}>
                <Text style={styles.title}>{b.equipmentName}</Text>
                <Text style={styles.sub}>{`${b.equipmentCode} · ${formatDateTime(b.booking.startAt)} → ${formatTime(b.booking.endAt)}`}</Text>
              </View>
              <Tag text={vi.equipment.statuses[b.booking.status] ?? b.booking.status} tone={bookingTone(b.booking.status)} />
            </View>
            <ButtonRow>
              {b.booking.status === 'Booked' && (
                <>
                  <View style={{ flex: 1 }}><Button title={vi.equipment.start} icon="play" variant="primary" onPress={() => act.mutate({ b, action: 'Start' })} loading={act.isPending} /></View>
                  <View style={{ flex: 1 }}><Button title={vi.equipment.cancelBooking} icon="close" onPress={() => act.mutate({ b, action: 'Cancel' })} disabled={act.isPending} /></View>
                </>
              )}
              {b.booking.status === 'In_Use' && (
                <View style={{ flex: 1 }}><Button title={vi.equipment.complete} icon="stop" variant="success" onPress={() => act.mutate({ b, action: 'Complete' })} loading={act.isPending} /></View>
              )}
            </ButtonRow>
          </View>
        ))}
        {past.length > 0 && <Text style={styles.group}>{vi.equipment.recent}</Text>}
        {past.map((b) => (
          <View key={b.booking.id} style={[styles.head, { paddingVertical: 6 }]}>
            <Text style={[styles.sub, { flex: 1 }]}>{`${b.equipmentCode} – ${b.equipmentName} · ${formatDateTime(b.booking.startAt)}`}</Text>
            <Tag text={vi.equipment.statuses[b.booking.status] ?? b.booking.status} />
          </View>
        ))}
      </Card>

      {can(P.equipment.read) && (
        <Card title={vi.equipment.title} icon="search">
          <Field label={vi.equipment.search} value={search} onChangeText={setSearch} autoCorrect={false} placeholder={vi.equipment.searchPlaceholder} />
          {found.isFetching && <Loading />}
          <ErrorText error={found.error} />
          {found.data?.items.length === 0 && <Empty text={vi.equipment.notFound} />}
          {found.data?.items.map((e) => (
            <View key={e.id} style={styles.item}>
              <View style={styles.head}>
                <IconBubble name="hardware-chip" tone={technicalTone(e.technicalStatus)} />
                <View style={{ flex: 1 }}>
                  <Text style={styles.title}>{e.name}</Text>
                  <Text style={styles.sub}>{[e.code, e.model].filter(Boolean).join(' · ')}</Text>
                </View>
                <Tag text={vi.equipment.technical[e.technicalStatus] ?? e.technicalStatus} tone={technicalTone(e.technicalStatus)} />
              </View>
              <ButtonRow>
                {can(P.booking.create) && <View style={{ flex: 1 }}><Button title={vi.equipment.book} icon="calendar-outline" onPress={() => setSelected({ id: e.id, action: 'book' })} /></View>}
                {can(P.maintenance.create) && e.technicalStatus === 'Operational' && (
                  <View style={{ flex: 1 }}><Button title={vi.equipment.reportFault} icon="warning-outline" variant="danger" onPress={() => setSelected({ id: e.id, action: 'fault' })} /></View>
                )}
              </ButtonRow>
              {selected?.id === e.id && selected.action === 'book' && (
                <BookingForm equipment={e} onCancel={() => setSelected(null)} onDone={() => done(vi.equipment.booked)} onError={fail} />
              )}
              {selected?.id === e.id && selected.action === 'fault' && (
                <View style={{ gap: 8 }}>
                  <Notice tone="warning" text={vi.equipment.confirmFault(e.name)} />
                  <ButtonRow>
                    <View style={{ flex: 1 }}><Button title={vi.common.cancel} onPress={() => setSelected(null)} /></View>
                    <View style={{ flex: 1 }}><Button title={vi.equipment.reportFault} icon="warning" variant="danger" loading={fault.isPending} onPress={() => fault.mutate(e)} /></View>
                  </ButtonRow>
                </View>
              )}
            </View>
          ))}
        </Card>
      )}
    </Screen>
  );
}

function BookingForm({ equipment, onCancel, onDone, onError }: { equipment: Equipment; onCancel: () => void; onDone: () => void; onError: (e: unknown) => void }) {
  const today = todayVn();
  const [date, setDate] = useState(() => formatDate(today));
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
    <View style={styles.form}>
      <Text style={styles.title}>{vi.equipment.bookTitle(equipment.name)}</Text>
      <View style={styles.chips}>
        <Chip label={vi.leave.today} selected={date === formatDate(today)} onPress={() => setDate(formatDate(today))} />
        <Chip label={vi.leave.tomorrow} selected={date === formatDate(addDays(today, 1))} onPress={() => setDate(formatDate(addDays(today, 1)))} />
      </View>
      <Field label={vi.equipment.date} value={date} onChangeText={setDate} keyboardType="numbers-and-punctuation" />
      <View style={{ flexDirection: 'row', gap: 10 }}>
        <View style={{ flex: 1 }}><Field label={vi.equipment.from} value={from} onChangeText={setFrom} keyboardType="numbers-and-punctuation" /></View>
        <View style={{ flex: 1 }}><Field label={vi.equipment.to} value={to} onChangeText={setTo} keyboardType="numbers-and-punctuation" /></View>
      </View>
      {invalid && <Notice tone="danger" text={vi.equipment.invalidTime} />}
      <ButtonRow>
        <View style={{ flex: 1 }}><Button title={vi.common.cancel} onPress={onCancel} /></View>
        <View style={{ flex: 2 }}><Button title={vi.equipment.book} icon="checkmark" variant="primary" onPress={submit} loading={book.isPending} /></View>
      </ButtonRow>
    </View>
  );
}

const styles = StyleSheet.create({
  item: { gap: 10, paddingVertical: 12, borderBottomWidth: StyleSheet.hairlineWidth, borderBottomColor: colors.border },
  head: { flexDirection: 'row', alignItems: 'center', gap: 12 },
  title: { fontSize: 15.5, fontWeight: '700', color: colors.text },
  sub: { fontSize: 13, color: colors.muted, marginTop: 2 },
  group: { fontSize: 12, fontWeight: '700', color: colors.muted, textTransform: 'uppercase', marginTop: 8 },
  form: { gap: 10, backgroundColor: '#f8fafc', borderRadius: 12, padding: 12 },
  chips: { flexDirection: 'row', flexWrap: 'wrap', gap: 8 },
});
