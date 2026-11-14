import { IdcardOutlined, LogoutOutlined, UserOutlined } from '@ant-design/icons';
import { Avatar, Dropdown, Layout, Menu, Space, Spin, Typography, theme, type MenuProps } from 'antd';
import { useMemo, useState } from 'react';
import { Navigate, Outlet, useLocation, useNavigate } from 'react-router-dom';
import { useAuth } from '@/auth/AuthContext';
import { NotificationBell } from '@/features/eml/NotificationsPage';
import { vi } from '@/i18n/vi';
import { isGroup, visibleNav } from './nav';
import { isPortalUser } from './PortalLayout';

const { Header, Sider, Content } = Layout;

export function AppLayout() {
  const { me, meLoading, canAny, logout } = useAuth();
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
    <Layout style={{ minHeight: '100vh' }}>
      <Sider collapsible collapsed={collapsed} onCollapse={setCollapsed} breakpoint="lg" width={232}>
        <div
          style={{
            height: 56,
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
        <Menu
          theme="dark"
          mode="inline"
          selectedKeys={selected}
          defaultOpenKeys={openKeys}
          items={menuItems}
          onClick={(e) => navigate(e.key)}
        />
      </Sider>
      <Layout>
        <Header
          style={{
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
                { key: 'logout', icon: <LogoutOutlined />, label: vi.auth.signOut },
              ],
              onClick: ({ key }) => {
                if (key === 'profile') navigate('/me/profile');
                if (key === 'logout') {
                  logout();
                  navigate('/login');
                }
              },
            }}
          >
            <span style={{ cursor: 'pointer', display: 'inline-flex', alignItems: 'center', gap: 8 }}>
              <Avatar size="small" icon={<UserOutlined />} />
              <Typography.Text>{me?.loginName ?? '…'}</Typography.Text>
            </span>
          </Dropdown>
          </Space>
        </Header>
        <Content style={{ margin: 24 }}>
          {meLoading ? <Spin size="large" style={{ display: 'block', marginTop: 120 }} /> : <Outlet />}
        </Content>
      </Layout>
    </Layout>
  );
}
