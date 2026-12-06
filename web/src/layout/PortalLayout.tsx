import { FileTextOutlined, KeyOutlined, LogoutOutlined, ShopOutlined, UserOutlined } from '@ant-design/icons';
import { Avatar, Dropdown, Layout, Menu, Spin, Typography, theme } from 'antd';
import { Suspense } from 'react';
import { Navigate, Outlet, useLocation, useNavigate } from 'react-router-dom';
import { useAuth } from '@/auth/AuthContext';
import { changePasswordUrl } from '@/auth/oidc';
import { NotificationBell } from '@/features/eml/NotificationCenter';
import { tx } from '@/i18n';
import { LanguageSwitch } from '@/shared/LanguageSwitch';
import { ThemeSwitch } from '@/shared/ThemeMode';

const { Header, Content } = Layout;

/** Tài khoản loại đối tác (cổng EXT – chốt 2026-11-14) chỉ dùng khu /portal, không thấy menu nội bộ. */
export const isPortalUser = (type: string | null | undefined) => type === 'Partner';

/** Bố cục tối giản cho khách hàng/đối tác: hồ sơ của tổ chức và thông tin tổ chức. */
export function PortalLayout() {
  const { me, meLoading, logout, isOidcSession } = useAuth();
  const navigate = useNavigate();
  const location = useLocation();
  const { token } = theme.useToken();

  if (me && !isPortalUser(me.type)) return <Navigate to="/" replace />;
  const selected = location.pathname.startsWith('/portal/profile') ? '/portal/profile' : '/portal';

  return (
    <Layout style={{ minHeight: '100vh' }}>
      <Header style={{ background: token.colorBgContainer, borderBottom: `1px solid ${token.colorBorderSecondary}`, display: 'flex', alignItems: 'center', gap: 24, padding: '0 24px' }}>
        <Typography.Text strong style={{ fontSize: 18, whiteSpace: 'nowrap' }}>{tx.app.name} · {tx.portal.title}</Typography.Text>
        <Menu
          mode="horizontal"
          selectedKeys={[selected]}
          style={{ flex: 1, minWidth: 0, borderBottom: 'none' }}
          items={[
            { key: '/portal', icon: <FileTextOutlined />, label: tx.portal.cases },
            { key: '/portal/profile', icon: <ShopOutlined />, label: tx.portal.profile },
          ]}
          onClick={(e) => navigate(e.key)}
        />
        <NotificationBell variant="portal" />
        <ThemeSwitch />
        <LanguageSwitch account />
        <Dropdown
          menu={{
            items: [
              ...(isOidcSession ? [{ key: 'password', icon: <KeyOutlined />, label: tx.auth.changePassword }] : []),
              { key: 'logout', icon: <LogoutOutlined />, label: tx.auth.signOut },
            ],
            onClick: ({ key }) => {
              if (key === 'password') return window.location.assign(changePasswordUrl());
              logout({ endSession: true });
              navigate('/login');
            },
          }}
        >
          <span style={{ cursor: 'pointer', display: 'inline-flex', alignItems: 'center', gap: 8 }}>
            <Avatar size="small" icon={<UserOutlined />} />
            <Typography.Text>{me?.loginName ?? '…'}</Typography.Text>
          </span>
        </Dropdown>
      </Header>
      <Content style={{ padding: 24, width: '100%', maxWidth: 1100, margin: '0 auto' }}>
        {meLoading ? <Spin size="large" style={{ display: 'block', marginTop: 120 }} /> : (
          <Suspense fallback={<Spin size="large" style={{ display: 'block', marginTop: 120 }} />}><Outlet /></Suspense>
        )}
      </Content>
    </Layout>
  );
}
