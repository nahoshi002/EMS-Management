import { useQuery } from '@tanstack/react-query';
import { router } from 'expo-router';
import { useState } from 'react';
import { Text, View } from 'react-native';
import { api, currentServer, unwrap } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { Avatar, Button, ButtonRow, Card, colors, ErrorText, Loading, Muted, Notice, Row, Screen, Tag } from '@/components/ui';
import { tx } from '@/i18n';
import { LanguageSwitch } from '@/components/LanguageSwitch';
import { ThemeSwitch } from '@/components/ThemeSwitch';
import { usePullRefresh } from '@/lib/listSearch';
import { themedStyles } from '@/lib/theme';

/** Cá nhân: thẻ nhân viên, lối vào hồ sơ / phiếu lương / đơn nghỉ / đổi ca, máy chủ đang dùng, đăng xuất (hỏi lại trước khi đăng xuất). */
export default function MeScreen() {
  const { me, can, logout } = useAuth();
  const [confirming, setConfirming] = useState(false);
  const profile = useQuery({ queryKey: ['myProfile'], queryFn: () => unwrap(api.GET('/api/v1/My_Profile')), enabled: !!me?.employeeId, retry: false });
  const pull = usePullRefresh(profile.refetch);
  const e = profile.data?.employee;
  const name = e?.name ?? me?.loginName ?? '';

  const links = [
    { show: !!me?.employeeId, icon: 'id-card' as const, title: tx.me.profile, subtitle: tx.me.profileHint, href: '/profile' as const, tone: 'primary' as const },
    { show: can(P.payslip.read), icon: 'wallet' as const, title: tx.me.payslips, subtitle: tx.me.payslipsHint, href: '/payslips' as const, tone: 'success' as const },
    { show: can(P.leave.create) || can(P.leave.read), icon: 'calendar' as const, title: tx.leave.title, subtitle: tx.time.leaveHint, href: '/leave' as const, tone: 'success' as const },
    { show: can(P.shiftSwap.create), icon: 'swap-horizontal' as const, title: tx.swaps.title, subtitle: tx.time.swapHint, href: '/swaps' as const, tone: 'warning' as const },
  ].filter((l) => l.show);

  return (
    <Screen {...pull}>
      <Card>
        <View style={styles.head}>
          <Avatar name={name || '?'} size={64} />
          <View style={{ flex: 1, gap: 4 }}>
            <Text style={styles.name}>{name}</Text>
            <Text style={styles.sub}>{[e?.code, me?.loginName].filter(Boolean).join(' · ')}</Text>
            {e && <Tag text={tx.me.statuses[e.status] ?? e.status} tone={e.status === 'Active' ? 'success' : 'default'} />}
          </View>
        </View>
        {!me?.employeeId && <Notice tone="primary" text={tx.me.noEmployee} />}
        {profile.isLoading && <Loading />}
        <ErrorText error={profile.error} />
        {e?.phone ? <Row icon="call" title={e.phone} subtitle={tx.me.phone} /> : null}
        {e?.email ? <Row icon="mail" title={e.email} subtitle={tx.me.email} last /> : null}
      </Card>

      {links.length > 0 && (
        <Card>
          {links.map((l, i) => (
            <Row key={l.href} icon={l.icon} iconTone={l.tone} title={l.title} subtitle={l.subtitle} onPress={() => router.push(l.href)} last={i === links.length - 1} />
          ))}
        </Card>
      )}

      <Card>
        <Row icon="server" iconTone="default" title={tx.me.serverLabel} subtitle={currentServer()} last />
      </Card>

      <Card title={tx.language.label} icon="language">
        <LanguageSwitch account />
      </Card>

      <Card title={tx.themeMode.label} icon="contrast">
        <ThemeSwitch account />
      </Card>

      {confirming ? (
        <Card>
          <Notice tone="warning" text={tx.me.logoutConfirm} />
          <ButtonRow>
            <View style={{ flex: 1 }}><Button title={tx.common.cancel} onPress={() => setConfirming(false)} /></View>
            <View style={{ flex: 1 }}><Button title={tx.me.logout} icon="log-out-outline" variant="danger" onPress={() => void logout()} testID="logout-confirm" /></View>
          </ButtonRow>
        </Card>
      ) : (
        <Button title={tx.me.logout} icon="log-out-outline" variant="danger" onPress={() => setConfirming(true)} />
      )}
      <Muted>{tx.me.version}</Muted>
    </Screen>
  );
}

const styles = themedStyles(() => ({
  head: { flexDirection: 'row', alignItems: 'center', gap: 14 },
  name: { fontSize: 19, fontWeight: '700', color: colors.text },
  sub: { fontSize: 13, color: colors.muted },
}));
