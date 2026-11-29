import { useQuery } from '@tanstack/react-query';
import { router } from 'expo-router';
import { useState } from 'react';
import { StyleSheet, Text, View } from 'react-native';
import { api, currentServer, unwrap } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { Avatar, Button, ButtonRow, Card, colors, ErrorText, Loading, Muted, Notice, Row, Screen, Tag } from '@/components/ui';
import { vi } from '@/i18n/vi';
import { usePullRefresh } from '@/lib/listSearch';

/** Cá nhân: thẻ nhân viên, lối vào hồ sơ / phiếu lương / đơn nghỉ / đổi ca, máy chủ đang dùng, đăng xuất (hỏi lại trước khi đăng xuất). */
export default function MeScreen() {
  const { me, can, logout } = useAuth();
  const [confirming, setConfirming] = useState(false);
  const profile = useQuery({ queryKey: ['myProfile'], queryFn: () => unwrap(api.GET('/api/v1/My_Profile')), enabled: !!me?.employeeId, retry: false });
  const pull = usePullRefresh(profile.refetch);
  const e = profile.data?.employee;
  const name = e?.name ?? me?.loginName ?? '';

  const links = [
    { show: !!me?.employeeId, icon: 'id-card' as const, title: vi.me.profile, subtitle: vi.me.profileHint, href: '/profile' as const, tone: 'primary' as const },
    { show: can(P.payslip.read), icon: 'wallet' as const, title: vi.me.payslips, subtitle: vi.me.payslipsHint, href: '/payslips' as const, tone: 'success' as const },
    { show: can(P.leave.create) || can(P.leave.read), icon: 'calendar' as const, title: vi.leave.title, subtitle: vi.time.leaveHint, href: '/leave' as const, tone: 'success' as const },
    { show: can(P.shiftSwap.create), icon: 'swap-horizontal' as const, title: vi.swaps.title, subtitle: vi.time.swapHint, href: '/swaps' as const, tone: 'warning' as const },
  ].filter((l) => l.show);

  return (
    <Screen {...pull}>
      <Card>
        <View style={styles.head}>
          <Avatar name={name || '?'} size={64} />
          <View style={{ flex: 1, gap: 4 }}>
            <Text style={styles.name}>{name}</Text>
            <Text style={styles.sub}>{[e?.code, me?.loginName].filter(Boolean).join(' · ')}</Text>
            {e && <Tag text={vi.me.statuses[e.status] ?? e.status} tone={e.status === 'Active' ? 'success' : 'default'} />}
          </View>
        </View>
        {!me?.employeeId && <Notice tone="primary" text={vi.me.noEmployee} />}
        {profile.isLoading && <Loading />}
        <ErrorText error={profile.error} />
        {e?.phone ? <Row icon="call" title={e.phone} subtitle={vi.me.phone} /> : null}
        {e?.email ? <Row icon="mail" title={e.email} subtitle={vi.me.email} last /> : null}
      </Card>

      {links.length > 0 && (
        <Card>
          {links.map((l, i) => (
            <Row key={l.href} icon={l.icon} iconTone={l.tone} title={l.title} subtitle={l.subtitle} onPress={() => router.push(l.href)} last={i === links.length - 1} />
          ))}
        </Card>
      )}

      <Card>
        <Row icon="server" iconTone="default" title={vi.me.serverLabel} subtitle={currentServer()} last />
      </Card>

      {confirming ? (
        <Card>
          <Notice tone="warning" text={vi.me.logoutConfirm} />
          <ButtonRow>
            <View style={{ flex: 1 }}><Button title={vi.common.cancel} onPress={() => setConfirming(false)} /></View>
            <View style={{ flex: 1 }}><Button title={vi.me.logout} icon="log-out-outline" variant="danger" onPress={() => void logout()} testID="logout-confirm" /></View>
          </ButtonRow>
        </Card>
      ) : (
        <Button title={vi.me.logout} icon="log-out-outline" variant="danger" onPress={() => setConfirming(true)} />
      )}
      <Muted>{vi.me.version}</Muted>
    </Screen>
  );
}

const styles = StyleSheet.create({
  head: { flexDirection: 'row', alignItems: 'center', gap: 14 },
  name: { fontSize: 19, fontWeight: '700', color: colors.text },
  sub: { fontSize: 13, color: colors.muted },
});
