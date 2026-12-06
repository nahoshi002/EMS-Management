import { useQuery } from '@tanstack/react-query';
import { router, type Href } from 'expo-router';
import { Text, View } from 'react-native';
import { api, unwrap } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { ActionTile, Avatar, Card, colors, Empty, ErrorText, IconBubble, Loading, Screen, Section, StatTile, type IconName, type Tone } from '@/components/ui';
import { useMemo } from 'react';
import { usePullRefresh } from '@/lib/listSearch';
import { useMyShifts, useShiftNames } from '@/lib/shifts';
import { formatDate, todayVn, weekday } from '@/lib/dates';
import { tx, locale } from '@/i18n';
import { severityTone } from '@/lib/tones';
import { themedStyles } from '@/lib/theme';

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

/** Trang chủ: lời chào + ngày, ca hôm nay, thao tác nhanh theo quyền, các ô "Việc của tôi" (GET /Me/Dashboard) bấm để mở màn liên quan. */
export default function HomeScreen() {
  const { me, can } = useAuth();
  const today = todayVn();
  const dashboard = useQuery({ queryKey: ['dashboard'], queryFn: () => unwrap(api.GET('/api/v1/Me/Dashboard')) });
  const profile = useQuery({ queryKey: ['myProfile'], queryFn: () => unwrap(api.GET('/api/v1/My_Profile')), enabled: !!me?.employeeId, retry: false });
  // Lịch ca dùng chung với Chấm công / Đổi ca (một truy vấn) – trang chủ chỉ lấy ca hôm nay.
  const myShifts = useMyShifts(me?.employeeId, can(P.shift.read));
  const todayShifts = useMemo(() => (myShifts.data ?? []).filter((s) => s.workDate === today), [myShifts.data, today]);
  const shiftName = useShiftNames(todayShifts.length > 0);
  const pull = usePullRefresh(dashboard.refetch, myShifts.refetch);
  const mine = (dashboard.data?.widgets ?? []).filter((w) => w.group === 'Me' && tx.home.widgets[w.key]);
  const swapsToAnswer = mine.find((w) => w.key === 'TIME.My_Swaps_To_Answer')?.value ?? 0;
  const name = profile.data?.employee.name ?? me?.loginName ?? '';

  const quick: { title: string; icon: IconName; href: Href; show: boolean; tone?: Tone; badge?: number }[] = [
    { title: tx.home.punch, icon: 'finger-print', href: '/time', show: can(P.mobilePunch.use) },
    { title: tx.home.leave, icon: 'calendar', href: '/leave', show: can(P.leave.create) || can(P.leave.read), tone: 'success' },
    { title: tx.home.swaps, icon: 'swap-horizontal', href: '/swaps', show: can(P.shiftSwap.create), tone: 'warning', badge: swapsToAnswer ?? 0 },
    { title: tx.home.equipment, icon: 'medkit', href: '/equipment', show: can(P.booking.create) || can(P.equipment.read), tone: 'danger' },
    { title: tx.home.payslips, icon: 'wallet', href: '/payslips', show: can(P.payslip.read), tone: 'success' },
    { title: tx.home.documents, icon: 'document-text', href: '/work', show: can(P.document.read) },
    { title: tx.home.profile, icon: 'id-card', href: '/profile', show: !!me?.employeeId, tone: 'default' },
  ];
  const planned = todayShifts.filter((s) => s.status === 'Planned');

  return (
    <Screen {...pull}>
      <View style={styles.hero}>
        <Avatar name={name || '?'} size={52} />
        <View style={{ flex: 1 }}>
          <Text style={styles.hello}>{tx.home.hello(me?.loginName ?? '')}</Text>
          {name && name !== me?.loginName ? <Text style={styles.name}>{name}</Text> : null}
          <Text style={styles.date}>{`${weekday(today)}, ${formatDate(today)}`}</Text>
        </View>
      </View>

      {can(P.shift.read) && !!me?.employeeId && (
        <Card>
          <View style={styles.today}>
            <IconBubble name="time" tone={planned.length > 0 ? 'primary' : 'default'} size={44} />
            <View style={{ flex: 1 }}>
              <Text style={styles.todayLabel}>{tx.home.todayShift}</Text>
              <Text style={styles.todayValue}>
                {myShifts.isLoading ? tx.common.loading : planned.length > 0 ? planned.map((s) => shiftName(s.workShiftId) || tx.home.hasShift).join(' · ') : tx.home.noShiftToday}
              </Text>
            </View>
          </View>
        </Card>
      )}

      <Card title={tx.home.quick} icon="flash">
        <View style={styles.grid}>
          {quick.filter((q) => q.show).map((q) => (
            <ActionTile key={q.title} title={q.title} icon={q.icon} tone={q.tone} badge={q.badge} onPress={() => router.push(q.href)} />
          ))}
        </View>
      </Card>

      <Section title={tx.home.stats} />
      {dashboard.isLoading && <Loading />}
      <ErrorText error={dashboard.error} />
      {!dashboard.isLoading && mine.length === 0 && <Card><Empty text={tx.common.empty} /></Card>}
      <View style={styles.stats}>
        {pairs(mine).map((pair, i) => (
          <View key={i} style={styles.statRow}>
            {pair.map((w) => {
              const tone = severityTone(w.severity);
              const route = WIDGET_ROUTES[w.key];
              return (
                <StatTile key={w.key} testID={`widget-${w.key}`} value={w.value == null ? '–' : w.value.toLocaleString(locale())} label={tx.home.widgets[w.key]}
                  tone={tone} note={tone === 'danger' ? tx.home.danger : tone === 'warning' ? tx.home.warning : undefined}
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

const styles = themedStyles(() => ({
  // Băng chào (giao diện 2026-12-06): nền navy thương hiệu, vạch đồng bên trái, chữ trắng – cùng kiểu băng chào bản web.
  hero: {
    flexDirection: 'row', alignItems: 'center', gap: 14, backgroundColor: colors.brand, borderRadius: 16, padding: 18,
    borderLeftWidth: 5, borderLeftColor: colors.accent,
  },
  hello: { fontSize: 20, fontWeight: '800', color: '#ffffff', letterSpacing: -0.2 },
  name: { fontSize: 14, color: 'rgba(255,255,255,0.9)', marginTop: 1 },
  date: { fontSize: 13, color: 'rgba(255,255,255,0.75)', marginTop: 3, textTransform: 'capitalize' },
  today: { flexDirection: 'row', alignItems: 'center', gap: 12 },
  todayLabel: { fontSize: 12.5, color: colors.muted },
  todayValue: { fontSize: 16, fontWeight: '700', color: colors.text, marginTop: 2 },
  grid: { flexDirection: 'row', flexWrap: 'wrap', rowGap: 8 },
  stats: { gap: 10 },
  statRow: { flexDirection: 'row', gap: 10 },
}));
