import { useQuery } from '@tanstack/react-query';
import { router, type Href } from 'expo-router';
import { StyleSheet, Text, View } from 'react-native';
import { api, unwrap } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { ActionTile, Avatar, Card, colors, Empty, ErrorText, IconBubble, Loading, Screen, Section, StatTile, type IconName, type Tone } from '@/components/ui';
import { useShiftNames } from '@/lib/shifts';
import { formatDate, todayVn, weekday } from '@/lib/dates';
import { vi } from '@/i18n/vi';

/** Ô "Việc của tôi" → màn hình tương ứng trong app (ô không có màn trên app thì chỉ hiện số). */
const WIDGET_ROUTES: Record<string, Href> = {
  'SYS.My_Pending_Tasks': '/work',
  'DOC.My_Assignments': '/work',
  'DOC.My_Reads': '/work',
  'EML.My_Unread_Notifications': '/notifications',
  'TIME.My_Shifts_Week': '/time',
  'TIME.My_Attendance_Month': '/time',
  'TIME.My_Swaps_To_Answer': '/swaps',
};
const severityTone = (s: string): Tone => (s === 'Danger' ? 'danger' : s === 'Warning' ? 'warning' : 'primary');

/** Trang chủ: lời chào + ngày, ca hôm nay, thao tác nhanh theo quyền, các ô "Việc của tôi" (GET /Me/Dashboard) bấm để mở màn liên quan. */
export default function HomeScreen() {
  const { me, can } = useAuth();
  const today = todayVn();
  const dashboard = useQuery({ queryKey: ['dashboard'], queryFn: () => unwrap(api.GET('/api/v1/Me/Dashboard')) });
  const profile = useQuery({ queryKey: ['myProfile'], queryFn: () => unwrap(api.GET('/api/v1/My_Profile')), enabled: !!me?.employeeId, retry: false });
  const todayShifts = useQuery({
    queryKey: ['myShifts', 'today', today],
    queryFn: () => unwrap(api.GET('/api/v1/Shift_Assignment', { params: { query: { Employee_ID: me!.employeeId!, From: today, To: today } } })),
    enabled: can(P.shift.read) && !!me?.employeeId,
  });
  const shiftName = useShiftNames((todayShifts.data?.length ?? 0) > 0);
  const mine = (dashboard.data?.widgets ?? []).filter((w) => w.group === 'Me' && vi.home.widgets[w.key]);
  const swapsToAnswer = mine.find((w) => w.key === 'TIME.My_Swaps_To_Answer')?.value ?? 0;
  const name = profile.data?.employee.name ?? me?.loginName ?? '';

  const quick: { title: string; icon: IconName; href: Href; show: boolean; tone?: Tone; badge?: number }[] = [
    { title: vi.home.punch, icon: 'finger-print', href: '/time', show: can(P.mobilePunch.use) },
    { title: vi.home.leave, icon: 'calendar', href: '/leave', show: can(P.leave.create) || can(P.leave.read), tone: 'success' },
    { title: vi.home.swaps, icon: 'swap-horizontal', href: '/swaps', show: can(P.shiftSwap.create), tone: 'warning', badge: swapsToAnswer ?? 0 },
    { title: vi.home.equipment, icon: 'medkit', href: '/equipment', show: can(P.booking.create) || can(P.equipment.read), tone: 'danger' },
    { title: vi.home.payslips, icon: 'wallet', href: '/payslips', show: can(P.payslip.read), tone: 'success' },
    { title: vi.home.documents, icon: 'document-text', href: '/work', show: can(P.document.read) },
    { title: vi.home.profile, icon: 'id-card', href: '/profile', show: !!me?.employeeId, tone: 'default' },
  ];
  const planned = (todayShifts.data ?? []).filter((s) => s.status === 'Planned');

  return (
    <Screen refreshing={dashboard.isFetching} onRefresh={() => { void dashboard.refetch(); void todayShifts.refetch(); }}>
      <View style={styles.hero}>
        <Avatar name={name || '?'} size={52} />
        <View style={{ flex: 1 }}>
          <Text style={styles.hello}>{vi.home.hello(me?.loginName ?? '')}</Text>
          {name && name !== me?.loginName ? <Text style={styles.name}>{name}</Text> : null}
          <Text style={styles.date}>{`${weekday(today)}, ${formatDate(today)}`}</Text>
        </View>
      </View>

      {can(P.shift.read) && !!me?.employeeId && (
        <Card>
          <View style={styles.today}>
            <IconBubble name="time" tone={planned.length > 0 ? 'primary' : 'default'} size={44} />
            <View style={{ flex: 1 }}>
              <Text style={styles.todayLabel}>{vi.home.todayShift}</Text>
              <Text style={styles.todayValue}>
                {todayShifts.isLoading ? vi.common.loading : planned.length > 0 ? planned.map((s) => shiftName(s.workShiftId) || vi.home.hasShift).join(' · ') : vi.home.noShiftToday}
              </Text>
            </View>
          </View>
        </Card>
      )}

      <Card title={vi.home.quick} icon="flash">
        <View style={styles.grid}>
          {quick.filter((q) => q.show).map((q) => (
            <ActionTile key={q.title} title={q.title} icon={q.icon} tone={q.tone} badge={q.badge} onPress={() => router.push(q.href)} />
          ))}
        </View>
      </Card>

      <Section title={vi.home.stats} />
      {dashboard.isLoading && <Loading />}
      <ErrorText error={dashboard.error} />
      {!dashboard.isLoading && mine.length === 0 && <Card><Empty text={vi.common.empty} /></Card>}
      <View style={styles.stats}>
        {pairs(mine).map((pair, i) => (
          <View key={i} style={styles.statRow}>
            {pair.map((w) => {
              const tone = severityTone(w.severity);
              const route = WIDGET_ROUTES[w.key];
              return (
                <StatTile key={w.key} testID={`widget-${w.key}`} value={w.value == null ? '–' : w.value.toLocaleString('vi-VN')} label={vi.home.widgets[w.key]}
                  tone={tone} note={tone === 'danger' ? vi.home.danger : tone === 'warning' ? vi.home.warning : undefined}
                  onPress={route ? () => router.push(route) : undefined} />
              );
            })}
            {pair.length === 1 && <View style={{ flex: 1 }} />}
          </View>
        ))}
      </View>
    </Screen>
  );
}

function pairs<T>(items: T[]): T[][] {
  const out: T[][] = [];
  for (let i = 0; i < items.length; i += 2) out.push(items.slice(i, i + 2));
  return out;
}

const styles = StyleSheet.create({
  hero: { flexDirection: 'row', alignItems: 'center', gap: 14, backgroundColor: colors.card, borderRadius: 14, padding: 16 },
  hello: { fontSize: 19, fontWeight: '700', color: colors.text },
  name: { fontSize: 14, color: colors.text, marginTop: 1 },
  date: { fontSize: 13, color: colors.muted, marginTop: 2, textTransform: 'capitalize' },
  today: { flexDirection: 'row', alignItems: 'center', gap: 12 },
  todayLabel: { fontSize: 12.5, color: colors.muted },
  todayValue: { fontSize: 16, fontWeight: '700', color: colors.text, marginTop: 2 },
  grid: { flexDirection: 'row', flexWrap: 'wrap', rowGap: 8 },
  stats: { gap: 10 },
  statRow: { flexDirection: 'row', gap: 10 },
});
