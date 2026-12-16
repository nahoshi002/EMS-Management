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
  // Trợ lý AI (2026-12-10): chỉ hiện khi máy chủ báo bật cho tài khoản này (nhân viên + đã có khóa API).
  const assistant = useQuery({ queryKey: ['assistantStatus'], queryFn: () => unwrap(api.GET('/api/v1/Assistant/Status')), retry: false, staleTime: 60_000 });
  const assistantOn = !!assistant.data?.enabled;
  const e = profile.data?.employee;
  const name = e?.name ?? me?.loginName ?? '';

  // Bước 4 (2026-12-06): đủ chức năng tự phục vụ + công việc trên app; mục chỉ hiện khi có quyền (máy chủ vẫn kiểm mọi API).
  const self = [
    { show: !!me?.employeeId, icon: 'id-card' as const, title: tx.me.profile, subtitle: tx.me.profileHint, href: '/profile' as const, tone: 'primary' as const },
    { show: !!me?.employeeId, icon: 'create' as const, title: tx.requests.title, subtitle: tx.me.requestsHint, href: '/requests' as const, tone: 'primary' as const },
    { show: !!me?.employeeId && can(P.mobilePunch.use), icon: 'scan' as const, title: tx.face.title, subtitle: tx.face.meHint, href: '/face' as const, tone: 'primary' as const },
    { show: can(P.payslip.read), icon: 'wallet' as const, title: tx.me.payslips, subtitle: tx.me.payslipsHint, href: '/payslips' as const, tone: 'success' as const },
    { show: !!me?.employeeId && can(P.attendance.read), icon: 'today' as const, title: tx.attendance.title, subtitle: tx.me.attendanceHint, href: '/attendance' as const, tone: 'success' as const },
    { show: can(P.leave.create) || can(P.leave.read), icon: 'calendar' as const, title: tx.leave.title, subtitle: tx.time.leaveHint, href: '/leave' as const, tone: 'success' as const },
    { show: can(P.shiftSwap.create), icon: 'swap-horizontal' as const, title: tx.swaps.title, subtitle: tx.time.swapHint, href: '/swaps' as const, tone: 'warning' as const },
    { show: assistantOn, icon: 'chatbubbles' as const, title: tx.assistant.title, subtitle: tx.me.assistantHint, href: '/assistant' as const, tone: 'primary' as const },
    { show: true, icon: 'finger-print' as const, title: tx.signing.title, subtitle: tx.me.signingHint, href: '/signing' as const, tone: 'default' as const },
  ].filter((l) => l.show);
  const work = [
    { show: !!me?.employeeId && can(P.roster.read), icon: 'people' as const, title: tx.roster.title, subtitle: tx.me.rosterHint, href: '/roster' as const, tone: 'primary' as const },
    { show: can(P.timesheet.read) || can(P.timesheet.approve), icon: 'timer' as const, title: tx.timesheet.title, subtitle: tx.me.timesheetHint, href: '/timesheets' as const, tone: 'primary' as const },
    { show: can(P.incident.report) || can(P.incident.read), icon: 'warning' as const, title: tx.incident.title, subtitle: tx.me.incidentHint, href: '/incidents' as const, tone: 'danger' as const },
    { show: can(P.equipment.read), icon: 'construct' as const, title: tx.maintenance.title, subtitle: tx.me.maintenanceHint, href: '/maintenance' as const, tone: 'warning' as const },
    { show: can(P.document.create), icon: 'attach' as const, title: tx.attachments.title, subtitle: tx.me.attachmentsHint, href: '/attachments' as const, tone: 'primary' as const },
    { show: can(P.delegation.read) || can(P.delegation.manage), icon: 'person-add' as const, title: tx.delegation.title, subtitle: tx.me.delegationHint, href: '/delegations' as const, tone: 'default' as const },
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

      {[{ title: tx.me.groupSelf, items: self }, { title: tx.me.groupWork, items: work }].filter((g) => g.items.length > 0).map((g) => (
        <Card key={g.title} title={g.title}>
          {g.items.map((l, i) => (
            <Row key={l.href} icon={l.icon} iconTone={l.tone} title={l.title} subtitle={l.subtitle} onPress={() => router.push(l.href)} last={i === g.items.length - 1}
              testID={`me-link-${l.href.slice(1)}`} />
          ))}
        </Card>
      ))}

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
