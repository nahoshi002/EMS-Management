import { useQuery } from '@tanstack/react-query';
import { router, type Href } from 'expo-router';
import { StyleSheet, Text, View } from 'react-native';
import { api, unwrap } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { Button, Card, colors, Empty, ErrorText, Loading, Screen } from '@/components/ui';
import { vi } from '@/i18n/vi';

/** Trang chủ: lời chào, thao tác nhanh theo quyền, các ô "Việc của tôi" từ trang tổng quan của máy chủ (GET /Me/Dashboard). */
export default function HomeScreen() {
  const { me, can } = useAuth();
  const dashboard = useQuery({ queryKey: ['dashboard'], queryFn: () => unwrap(api.GET('/api/v1/Me/Dashboard')) });
  const mine = (dashboard.data?.widgets ?? []).filter((w) => w.group === 'Me' && vi.home.widgets[w.key]);

  const quick: { title: string; href: Href; show: boolean }[] = [
    { title: vi.home.punch, href: '/time', show: can(P.mobilePunch.use) },
    { title: vi.home.equipment, href: '/equipment', show: can(P.booking.create) },
    { title: vi.home.leave, href: '/leave', show: can(P.leave.create) },
    { title: vi.home.payslips, href: '/payslips', show: can(P.payslip.read) },
  ];

  return (
    <Screen refreshing={dashboard.isFetching} onRefresh={() => void dashboard.refetch()}>
      <Text style={styles.hello}>{vi.home.hello(me?.loginName ?? '')}</Text>
      <Card title={vi.home.quick}>
        <View style={styles.grid}>
          {quick.filter((q) => q.show).map((q) => (
            <View key={q.title} style={styles.cell}>
              <Button title={q.title} variant="primary" onPress={() => router.push(q.href)} />
            </View>
          ))}
        </View>
      </Card>
      <Card title={vi.home.stats}>
        {dashboard.isLoading && <Loading />}
        <ErrorText error={dashboard.error} />
        {!dashboard.isLoading && mine.length === 0 && <Empty text={vi.common.empty} />}
        <View style={styles.grid}>
          {mine.map((w) => (
            <View key={w.key} style={[styles.cell, styles.tile]} testID={`widget-${w.key}`}>
              <Text style={[styles.value, w.severity === 'Danger' && { color: colors.danger }, w.severity === 'Warning' && { color: colors.warning }]}>
                {w.value ?? '–'}
              </Text>
              <Text style={styles.tileLabel}>{vi.home.widgets[w.key]}</Text>
            </View>
          ))}
        </View>
      </Card>
    </Screen>
  );
}

const styles = StyleSheet.create({
  hello: { fontSize: 20, fontWeight: '600', color: colors.text },
  grid: { flexDirection: 'row', flexWrap: 'wrap', marginHorizontal: -4 },
  cell: { width: '50%', padding: 4 },
  tile: { alignItems: 'flex-start' },
  value: { fontSize: 26, fontWeight: '700', color: colors.primary },
  tileLabel: { fontSize: 13, color: colors.muted },
});
