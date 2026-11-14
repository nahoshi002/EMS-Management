import { useQuery } from '@tanstack/react-query';
import { router } from 'expo-router';
import { api, unwrap } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { PunchCard } from '@/components/PunchCard';
import { Button, Card, Empty, ErrorText, Loading, Row, Screen, Tag } from '@/components/ui';
import { addDays, formatDate, formatDateTime, todayVn, weekday } from '@/lib/dates';
import { vi } from '@/i18n/vi';

/** Tab Chấm công: nút chấm công GPS, lượt chấm 7 ngày, lịch ca 14 ngày tới, lối vào đơn nghỉ. */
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
  // Tên ca: cần quyền xem danh mục ca; không có thì chỉ hiện ngày.
  const workShifts = useQuery({
    queryKey: ['workShifts'],
    queryFn: () => unwrap(api.GET('/api/v1/Work_Shift', { params: { query: { Page_Size: 200 } } })),
    enabled: (shifts.data?.length ?? 0) > 0,
    retry: false,
  });
  const shiftName = (id: string) => {
    const s = workShifts.data?.items.find((w) => w.id === id);
    return s ? `${s.code} · ${s.startTime.slice(0, 5)}–${s.endTime.slice(0, 5)}` : '';
  };

  const refreshing = punches.isFetching || shifts.isFetching;
  return (
    <Screen refreshing={refreshing} onRefresh={() => { void punches.refetch(); void shifts.refetch(); }}>
      <PunchCard />
      {can(P.mobilePunch.use) && (
        <Card title={vi.punch.history}>
          {punches.isLoading && <Loading />}
          <ErrorText error={punches.error} />
          {punches.data?.length === 0 && <Empty text={vi.common.empty} />}
          {punches.data?.map((p) => (
            <Row
              key={p.punch.id}
              title={formatDateTime(p.punch.occurredAt)}
              subtitle={[p.geofenceName, p.punch.distanceMeters != null ? vi.punch.distance(p.punch.distanceMeters) : null,
                p.punch.reviewReason ? vi.punch.reasons[p.punch.reviewReason] : null].filter(Boolean).join(' · ')}
              right={<Tag text={vi.punch.statuses[p.punch.status] ?? p.punch.status}
                tone={p.punch.status === 'Accepted' ? 'success' : p.punch.status === 'Rejected' ? 'danger' : 'warning'} />}
            />
          ))}
        </Card>
      )}
      {can(P.shift.read) && (
        <Card title={vi.shifts.title}>
          {shifts.isLoading && <Loading />}
          <ErrorText error={shifts.error} />
          {shifts.data?.length === 0 && <Empty text={vi.shifts.none} />}
          {shifts.data?.filter((s) => s.status === 'Planned').map((s) => (
            <Row key={s.id} title={`${weekday(s.workDate)} ${formatDate(s.workDate)}`} subtitle={shiftName(s.workShiftId)} />
          ))}
        </Card>
      )}
      {(can(P.leave.create) || can(P.leave.read)) && <Button title={vi.leave.title} onPress={() => router.push('/leave')} />}
    </Screen>
  );
}
