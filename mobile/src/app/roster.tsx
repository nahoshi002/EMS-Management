import { useQuery } from '@tanstack/react-query';
import { useMemo, useState } from 'react';
import { Text, View } from 'react-native';
import { api, unwrap, type Schemas } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { Button, ButtonRow, Card, colors, Empty, ErrorText, Loading, Muted, Screen, Tag } from '@/components/ui';
import { tx } from '@/i18n';
import { addDays, formatDate, todayVn, weekday } from '@/lib/dates';
import { themedStyles } from '@/lib/theme';

type Roster = Schemas['RosterDto'];

/** Bảng nên xem trong khoa: bản mới nhất của mỗi kỳ, ưu tiên bản đã công bố; sắp theo ngày bắt đầu. */
export function latestPerPeriod(rosters: Roster[]): Roster[] {
  const byPeriod = new Map<string, Roster>();
  for (const r of rosters) {
    if (r.status === 'Cancelled' || r.status === 'Superseded') continue;
    const key = `${r.startDate}|${r.endDate}`;
    const cur = byPeriod.get(key);
    const rank = (x: Roster) => (x.status === 'Published' ? 100_000 : 0) + x.versionNumber; // đã công bố trước, rồi bản mới hơn
    if (!cur || rank(r) > rank(cur)) byPeriod.set(key, r);
  }
  return [...byPeriod.values()].sort((a, b) => a.startDate.localeCompare(b.startDate));
}

/**
 * Lịch trực khoa (bước 4 – 2026-12-06, chủ dự án: "xem lịch trực khoa"): bảng phân ca của khoa chính của tôi, theo ngày – ca – người.
 * Chỉ xem; lập/sửa/trình bảng phân ca làm trên web. Máy chủ lọc theo phạm vi quyền TIME.Roster.Read.
 */
export default function RosterScreen() {
  const { me, can } = useAuth();
  const today = todayVn();
  const profile = useQuery({ queryKey: ['myProfile'], queryFn: () => unwrap(api.GET('/api/v1/My_Profile')), enabled: !!me?.employeeId, retry: false });
  const departmentId = profile.data?.assignments.find((a) => a.isPrimary && (!a.effectiveTo || a.effectiveTo >= today))?.departmentId
    ?? profile.data?.assignments[0]?.departmentId;
  const rosters = useQuery({
    queryKey: ['rosters', departmentId],
    queryFn: () => unwrap(api.GET('/api/v1/Roster', { params: { query: { Department_ID: departmentId!, From: addDays(today, -62), To: addDays(today, 62) } } })),
    enabled: !!departmentId && can(P.roster.read),
  });
  const periods = useMemo(() => latestPerPeriod(rosters.data ?? []), [rosters.data]);
  const [picked, setPicked] = useState<number | null>(null);
  const current = periods.findIndex((r) => r.startDate <= today && today <= r.endDate);
  const index = picked ?? (current >= 0 ? current : periods.length - 1);
  const roster = periods[index];
  const view = useQuery({
    queryKey: ['roster', roster?.id],
    queryFn: () => unwrap(api.GET('/api/v1/Roster/{id}', { params: { path: { id: roster!.id } } })),
    enabled: !!roster,
  });
  const shifts = useQuery({
    queryKey: ['workShifts'],
    queryFn: () => unwrap(api.GET('/api/v1/Work_Shift', { params: { query: { Page_Size: 200 } } })),
    staleTime: 10 * 60_000,
    retry: false,
  });
  const shiftName = (id: string) => shifts.data?.items.find((s) => s.id === id)?.name ?? '—';

  const days = useMemo(() => {
    const v = view.data;
    if (!v) return [];
    const names = new Map(v.employees.map((e) => [e.employeeId, e.name]));
    const result: { date: string; shifts: { shiftId: string; people: string[] }[] }[] = [];
    for (let d = v.roster.startDate; d <= v.roster.endDate; d = addDays(d, 1)) {
      const entries = v.entries.filter((e) => e.workDate === d && e.status !== 'Cancelled');
      const byShift = new Map<string, string[]>();
      for (const e of entries) byShift.set(e.workShiftId, [...(byShift.get(e.workShiftId) ?? []), names.get(e.employeeId) ?? '—']);
      result.push({ date: d, shifts: [...byShift.entries()].map(([shiftId, people]) => ({ shiftId, people: people.sort() })) });
    }
    return result;
  }, [view.data]);

  const t = tx.roster;
  if (profile.isLoading) return <Screen><Loading /></Screen>;
  return (
    <Screen onRefresh={() => void Promise.all([rosters.refetch(), view.refetch()])} refreshing={rosters.isRefetching || view.isRefetching}>
      {!departmentId && <Muted>{t.noDepartment}</Muted>}
      <ErrorText error={rosters.error ?? view.error} />
      {(rosters.isLoading || view.isLoading) && <Loading />}
      {departmentId && !rosters.isLoading && periods.length === 0 && <Card><Empty text={t.none} icon="calendar-outline" /></Card>}
      {roster && (
        <>
          <ButtonRow>
            <View style={{ flex: 1 }}><Button small icon="chevron-back" title={t.prev} disabled={index <= 0} onPress={() => setPicked(index - 1)} /></View>
            <View style={{ flex: 1 }}><Button small icon="chevron-forward" title={t.next} disabled={index >= periods.length - 1} onPress={() => setPicked(index + 1)} /></View>
          </ButtonRow>
          <View style={styles.periodRow}>
            <Text style={styles.period}>{t.period(formatDate(roster.startDate), formatDate(roster.endDate), roster.versionNumber)}</Text>
            <Tag text={t.statuses[roster.status] ?? roster.status} tone={roster.status === 'Published' ? 'success' : 'warning'} />
          </View>
        </>
      )}
      {days.map((d) => (
        <Card key={d.date} style={d.date === today ? { borderColor: colors.primary, borderWidth: 1.5 } : undefined}>
          <Text style={styles.day}>{`${weekday(d.date)} ${formatDate(d.date)}`}</Text>
          {d.shifts.length === 0 && <Muted>{t.nobody}</Muted>}
          {d.shifts.map((s) => (
            <View key={s.shiftId} style={styles.shift}>
              <Text style={styles.shiftName}>{shiftName(s.shiftId)}</Text>
              <Text style={styles.people}>{s.people.join(', ')}</Text>
            </View>
          ))}
        </Card>
      ))}
    </Screen>
  );
}

const styles = themedStyles(() => ({
  periodRow: { flexDirection: 'row', alignItems: 'center', justifyContent: 'space-between', gap: 8 },
  period: { fontSize: 14.5, fontWeight: '600', color: colors.text, flex: 1 },
  day: { fontSize: 15, fontWeight: '700', color: colors.text },
  shift: { flexDirection: 'row', gap: 10, paddingVertical: 4 },
  shiftName: { width: 90, fontSize: 13.5, fontWeight: '600', color: colors.primary },
  people: { flex: 1, fontSize: 14, color: colors.text },
}));
