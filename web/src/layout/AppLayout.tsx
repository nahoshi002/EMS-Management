import { IdcardOutlined, KeyOutlined, LogoutOutlined, UserOutlined } from '@ant-design/icons';
import { Avatar, Dropdown, Layout, Menu, Space, Spin, Typography, theme, type MenuProps } from 'antd';
import { useMemo, useState } from 'react';
import { Navigate, Outlet, useLocation, useNavigate } from 'react-router-dom';
import { useAuth } from '@/auth/AuthContext';
import { changePasswordUrl } from '@/auth/oidc';
import { NotificationBell } from '@/features/eml/NotificationsPage';
import { vi } from '@/i18n/vi';
import { isGroup, visibleNav } from './nav';
import { isPortalUser } from './PortalLayout';
import { EmployeeAvatar } from '@/shared/EmployeePhoto';

const { Header, Sider, Content } = Layout;

export function AppLayout() {
  const { me, meLoading, canAny, logout, isOidcSession } = useAuth();
  const navigate = useNavigate();
  const location = useLocation();
  const [collapsed, setCollapsed] = useState(false);
  const { token } = theme.useToken();

  const items = useMemo(() => visibleNav(canAny), [canAny]);

  const menuItems: MenuProps['items'] = items.map((item) =>
    isGroup(item)
      ? {
          key: item.key,
          icon: item.icon,
          label: item.label,
          children: item.children.map((c) => ({ key: c.path, icon: c.icon, label: c.label })),
        }
      : { key: item.path, icon: item.icon, label: item.label },
  );

  const selected = useMemo(() => {
    const leaves = items.flatMap((i) => (isGroup(i) ? i.children : [i])).map((l) => l.path);
    const match = leaves
      .filter((p) => (p === '/' ? location.pathname === '/' : location.pathname.startsWith(p)))
      .sort((a, b) => b.length - a.length)[0];
    return match ? [match] : [];
  }, [items, location.pathname]);

  const openKeys = items.filter(isGroup).filter((g) => g.children.some((c) => selected.includes(c.path))).map((g) => g.key);

  // Tài khoản đối tác (cổng EXT) không dùng giao diện nội bộ.
  if (me && isPortalUser(me.type)) return <Navigate to="/portal" replace />;

  return (
    // Khung cố định theo chiều cao màn hình: menu trái và nội dung chính cuộn độc lập (logo, thanh tiêu đề luôn hiển thị).
    <Layout style={{ height: '100vh', overflow: 'hidden' }}>
      <Sider collapsible collapsed={collapsed} onCollapse={setCollapsed} breakpoint="lg" width={232} style={{ height: '100vh' }}>
        <div style={{ display: 'flex', flexDirection: 'column', height: '100%' }}>
          <div
            style={{
              height: 56,
              flex: '0 0 auto',
              display: 'flex',
              alignItems: 'center',
              justifyContent: 'center',
              color: '#fff',
              fontWeight: 600,
              fontSize: collapsed ? 16 : 18,
              letterSpacing: 0.5,
            }}
          >
            {collapsed ? vi.app.shortName : vi.app.name}
          </div>
          <nav
            aria-label={vi.app.name}
            style={{ flex: '1 1 auto', minHeight: 0, overflowY: 'auto', overflowX: 'hidden', scrollbarWidth: 'thin', scrollbarColor: 'rgba(255,255,255,0.35) transparent' }}
          >
            <Menu
              theme="dark"
              mode="inline"
              selectedKeys={selected}
              defaultOpenKeys={openKeys}
              items={menuItems}
              onClick={(e) => navigate(e.key)}
            />
          </nav>
        </div>
      </Sider>
      <Layout style={{ height: '100vh', overflow: 'hidden' }}>
        <Header
          style={{
            flex: '0 0 auto',
            background: token.colorBgContainer,
            padding: '0 24px',
            display: 'flex',
            justifyContent: 'flex-end',
            alignItems: 'center',
            borderBottom: `1px solid ${token.colorBorderSecondary}`,
          }}
        >
          <Space size="middle">
          <NotificationBell />
          <Dropdown
            menu={{
              items: [
                // FR-HR-008: "Hồ sơ của tôi" khi tài khoản gắn nhân viên (không cần quyền HR).
                ...(me?.employeeId ? [{ key: 'profile', icon: <IdcardOutlined />, label: vi.self.myProfile }] : []),
                ...(isOidcSession ? [{ key: 'password', icon: <KeyOutlined />, label: vi.auth.changePassword }] : []),
                { key: 'logout', icon: <LogoutOutlined />, label: vi.auth.signOut },
              ],
              onClick: ({ key }) => {
                if (key === 'profile') navigate('/me/profile');
                if (key === 'password') window.location.assign(changePasswordUrl());
                if (key === 'logout') {
                  logout({ endSession: true });
                  navigate('/login');
                }
              },
            }}
          >
            <span style={{ cursor: 'pointer', display: 'inline-flex', alignItems: 'center', gap: 8 }}>
              {me?.employeeId ? <EmployeeAvatar size="small" path="/api/v1/My_Profile/Photo" alt={me.loginName} /> : <Avatar size="small" icon={<UserOutlined />} />}
              <Typography.Text>{me?.loginName ?? '…'}</Typography.Text>
            </span>
          </Dropdown>
          </Space>
        </Header>
        <Content style={{ flex: '1 1 auto', minHeight: 0, overflowY: 'auto', padding: 24 }}>
          {meLoading ? <Spin size="large" style={{ display: 'block', marginTop: 120 }} /> : <Outlet />}
        </Content>
      </Layout>
    </Layout>
  );
}
