import { useQuery } from '@tanstack/react-query';
import { router } from 'expo-router';
import { api, currentServer, unwrap } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { Button, Card, ErrorText, Loading, Muted, Row, Screen } from '@/components/ui';
import { vi } from '@/i18n/vi';

/** Cá nhân: thông tin nhân viên (GET /My_Profile), lối vào phiếu lương, đăng xuất (ngừng nhận thông báo đẩy trên máy này). */
export default function MeScreen() {
  const { me, can, logout } = useAuth();
  const profile = useQuery({ queryKey: ['myProfile'], queryFn: () => unwrap(api.GET('/api/v1/My_Profile')), enabled: !!me?.employeeId, retry: false });
  const e = profile.data?.employee;

  return (
    <Screen refreshing={profile.isFetching} onRefresh={() => void profile.refetch()}>
      <Card title={e?.name ?? me?.loginName ?? ''}>
        {!me?.employeeId && <Muted>{vi.me.noEmployee}</Muted>}
        {profile.isLoading && <Loading />}
        <ErrorText error={profile.error} />
        {e && (
          <>
            <Row title={vi.me.code} right={<Muted>{e.code}</Muted>} />
            {e.phone ? <Row title={vi.me.phone} right={<Muted>{e.phone}</Muted>} /> : null}
            {e.email ? <Row title={vi.me.email} right={<Muted>{e.email}</Muted>} /> : null}
          </>
        )}
      </Card>
      {can(P.payslip.read) && <Button title={vi.me.payslips} onPress={() => router.push('/payslips')} />}
      <Muted>{vi.me.server(currentServer())}</Muted>
      <Button title={vi.me.logout} variant="danger" onPress={() => void logout()} />
    </Screen>
  );
}
