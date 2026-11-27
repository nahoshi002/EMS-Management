import { useQuery } from '@tanstack/react-query';
import { router } from 'expo-router';
import { StyleSheet, Text, View } from 'react-native';
import { api, unwrap } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { PunchCard } from '@/components/PunchCard';
import { PunchMapCard } from '@/components/PunchMapCard';
import { Button, Card, colors, Empty, ErrorText, Loading, Row, Screen, Tag } from '@/components/ui';
import { addDays, formatDate, formatDateTime, todayVn, weekday } from '@/lib/dates';
import { useShiftNames } from '@/lib/shifts';
import { vi } from '@/i18n/vi';

/** Tab Chấm công: nút chấm công GPS, lối vào đơn nghỉ / đổi ca, lịch ca 14 ngày tới, lượt chấm 7 ngày. */
export default function TimeScreen() {
  const { me, can } = useAuth();
  const today = todayVn();
  const punches = useQuery({
    queryKey: ['myPunches'],
    queryFn: () => unwrap(api.GET('/api/v1/Mobile_Punch/Mine')),
    enabled: can(P.mobilePunch.use),
  });
  const shifts = useQuery({
    queryKey: ['myShifts', today],
    queryFn: () => unwrap(api.GET('/api/v1/Shift_Assignment', { params: { query: { Employee_ID: me!.employeeId!, From: today, To: addDays(today, 13) } } })),
    enabled: can(P.shift.read) && !!me?.employeeId,
  });
  const shiftName = useShiftNames((shifts.data?.length ?? 0) > 0);
  const planned = (shifts.data ?? []).filter((s) => s.status === 'Planned').sort((a, b) => a.workDate.localeCompare(b.workDate));
  const canLeave = can(P.leave.create) || can(P.leave.read);
  const canSwap = can(P.shiftSwap.create);

  const refreshing = punches.isFetching || shifts.isFetching;
  return (
    <Screen refreshing={refreshing} onRefresh={() => { void punches.refetch(); void shifts.refetch(); }}>
      <PunchCard />
      <PunchMapCard />
      {(canLeave || canSwap) && (
        <Card>
          {canLeave && <Row icon="calendar" iconTone="success" title={vi.leave.title} subtitle={vi.time.leaveHint} onPress={() => router.push('/leave')} last={!canSwap} />}
          {canSwap && <Row icon="swap-horizontal" iconTone="warning" title={vi.swaps.title} subtitle={vi.time.swapHint} onPress={() => router.push('/swaps')} last />}
        </Card>
      )}
      {can(P.shift.read) && (
        <Card title={vi.shifts.title} icon="calendar-outline">
          {shifts.isLoading && <Loading />}
          <ErrorText error={shifts.error} />
          {!shifts.isLoading && planned.length === 0 && <Empty text={vi.shifts.none} icon="calendar-clear-outline" />}
          {planned.map((s, i) => {
            const isToday = s.workDate === today;
            return (
              <View key={s.id} style={[styles.shift, i === planned.length - 1 && { borderBottomWidth: 0 }]}>
                <View style={[styles.dateBox, isToday && styles.dateBoxToday]}>
                  <Text style={[styles.dateDay, isToday && styles.dateToday]}>{s.workDate.slice(8, 10)}</Text>
                  <Text style={[styles.dateMonth, isToday && styles.dateToday]}>{`Th${Number(s.workDate.slice(5, 7))}`}</Text>
                </View>
                <View style={{ flex: 1 }}>
                  <Text style={styles.shiftTitle}>{isToday ? vi.shifts.today : weekday(s.workDate)}</Text>
                  <Text style={styles.shiftSub}>{shiftName(s.workShiftId) || formatDate(s.workDate)}</Text>
                </View>
                {canSwap && !isToday && (
                  <Button small icon="swap-horizontal" title={vi.swaps.request}
                    onPress={() => router.push({ pathname: '/swaps', params: { shift: s.id } })} />
                )}
              </View>
            );
          })}
        </Card>
      )}
      {can(P.mobilePunch.use) && (
        <Card title={vi.punch.history} icon="time-outline">
          {punches.isLoading && <Loading />}
          <ErrorText error={punches.error} />
          {punches.data?.length === 0 && <Empty text={vi.common.empty} />}
          {punches.data?.map((p, i) => (
            <Row
              key={p.punch.id}
              last={i === (punches.data?.length ?? 0) - 1}
              icon={p.punch.status === 'Accepted' ? 'checkmark' : p.punch.status === 'Rejected' ? 'close' : 'hourglass-outline'}
              iconTone={p.punch.status === 'Accepted' ? 'success' : p.punch.status === 'Rejected' ? 'danger' : 'warning'}
              title={formatDateTime(p.punch.occurredAt)}
              subtitle={[p.geofenceName, p.punch.distanceMeters != null ? vi.punch.distance(p.punch.distanceMeters) : null,
                p.punch.reviewReason ? vi.punch.reasons[p.punch.reviewReason] : null].filter(Boolean).join(' · ')}
              right={<Tag text={vi.punch.statuses[p.punch.status] ?? p.punch.status}
                tone={p.punch.status === 'Accepted' ? 'success' : p.punch.status === 'Rejected' ? 'danger' : 'warning'} />}
            />
          ))}
        </Card>
      )}
    </Screen>
  );
}

const styles = StyleSheet.create({
  shift: { flexDirection: 'row', alignItems: 'center', gap: 12, paddingVertical: 10, borderBottomWidth: StyleSheet.hairlineWidth, borderBottomColor: colors.border },
  dateBox: { width: 48, height: 48, borderRadius: 10, backgroundColor: '#f3f4f6', alignItems: 'center', justifyContent: 'center' },
  dateBoxToday: { backgroundColor: colors.primary },
  dateDay: { fontSize: 18, fontWeight: '800', color: colors.text, lineHeight: 20 },
  dateMonth: { fontSize: 11, color: colors.muted, fontWeight: '600' },
  dateToday: { color: '#fff' },
  shiftTitle: { fontSize: 15, fontWeight: '600', color: colors.text, textTransform: 'capitalize' },
  shiftSub: { fontSize: 13, color: colors.muted, marginTop: 2 },
});
