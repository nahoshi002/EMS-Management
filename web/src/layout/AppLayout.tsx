import { IdcardOutlined, KeyOutlined, LogoutOutlined, SafetyCertificateOutlined, UserOutlined } from '@ant-design/icons';
import { Avatar, Dropdown, Layout, Menu, Space, Spin, Typography, theme, type MenuProps } from 'antd';
import { useMemo, useState, Suspense } from 'react';
import { Navigate, Outlet, useLocation, useNavigate } from 'react-router-dom';
import { useAuth } from '@/auth/AuthContext';
import { changePasswordUrl } from '@/auth/oidc';
import { NotificationBell } from '@/features/eml/NotificationCenter';
import { isGroup, visibleNav } from './nav';
import { isPortalUser } from './PortalLayout';
import { EmployeeAvatar } from '@/shared/EmployeePhoto';
import { BRAND } from '@/shared/theme';
import { tx } from '@/i18n';
import { LanguageSwitch } from '@/shared/LanguageSwitch';
import { ThemeSwitch } from '@/shared/ThemeMode';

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

  // Tên trang hiện tại cho thanh tiêu đề: "Nhóm / Trang" (rà soát giao diện 2026-11-22).
  const current = useMemo(() => {
    for (const i of items) {
      if (isGroup(i)) {
        const leaf = i.children.find((c) => selected.includes(c.path));
        if (leaf) return { group: i.label, page: leaf.label };
      } else if (selected.includes(i.path)) return { group: null, page: i.label };
    }
    return null;
  }, [items, selected]);

  const openKeys = items.filter(isGroup).filter((g) => g.children.some((c) => selected.includes(c.path))).map((g) => g.key);

  // Tài khoản đối tác (cổng EXT) không dùng giao diện nội bộ.
  if (me && isPortalUser(me.type)) return <Navigate to="/portal" replace />;

  return (
    // Khung cố định theo chiều cao màn hình: menu trái và nội dung chính cuộn độc lập (logo, thanh tiêu đề luôn hiển thị).
    <Layout style={{ height: '100vh', overflow: 'hidden' }}>
      <Sider collapsible collapsed={collapsed} onCollapse={setCollapsed} breakpoint="lg" width={252} style={{ height: '100vh' }}>
        <div style={{ display: 'flex', flexDirection: 'column', height: '100%' }}>
          <div
            style={{
              height: 56,
              flex: '0 0 auto',
              display: 'flex',
              alignItems: 'center',
              justifyContent: collapsed ? 'center' : 'flex-start',
              gap: 10,
              padding: collapsed ? 0 : '0 20px',
              color: '#fff',
              borderBottom: '1px solid rgba(255,255,255,0.08)',
            }}
            title={tx.app.name}
          >
            <span style={{
              width: 32, height: 32, borderRadius: 8, background: BRAND, display: 'inline-flex', alignItems: 'center', justifyContent: 'center',
              fontWeight: 700, fontSize: 11, letterSpacing: 0.5, flex: '0 0 auto',
            }}>{tx.app.shortName}</span>
            {!collapsed && (
              <span style={{ display: 'flex', flexDirection: 'column', lineHeight: 1.2, minWidth: 0 }}>
                <span style={{ fontWeight: 600, fontSize: 15, whiteSpace: 'nowrap' }}>{tx.app.brandTitle}</span>
                <span style={{ fontSize: 11, opacity: 0.65, whiteSpace: 'nowrap' }}>{tx.app.brandSubtitle}</span>
              </span>
            )}
          </div>
          <nav
            aria-label={tx.app.name}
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
            justifyContent: 'space-between',
            alignItems: 'center',
            gap: 16,
            borderBottom: `1px solid ${token.colorBorderSecondary}`,
          }}
        >
          <div style={{ minWidth: 0, overflow: 'hidden', whiteSpace: 'nowrap', textOverflow: 'ellipsis' }}>
            {current?.group && <Typography.Text type="secondary">{current.group} <span aria-hidden>/</span> </Typography.Text>}
            {current && <Typography.Text strong style={{ fontSize: 15 }}>{current.page}</Typography.Text>}
          </div>
          <Space size="middle" style={{ flex: '0 0 auto' }}>
          <ThemeSwitch account />
          <LanguageSwitch account />
          <NotificationBell />
          <Dropdown
            menu={{
              items: [
                // FR-HR-008: "Hồ sơ của tôi" khi tài khoản gắn nhân viên (không cần quyền HR).
                ...(me?.employeeId ? [{ key: 'profile', icon: <IdcardOutlined />, label: tx.self.myProfile }] : []),
                { key: 'signing', icon: <SafetyCertificateOutlined />, label: tx.signing.mine },
                ...(isOidcSession ? [{ key: 'password', icon: <KeyOutlined />, label: tx.auth.changePassword }] : []),
                { key: 'logout', icon: <LogoutOutlined />, label: tx.auth.signOut },
              ],
              onClick: ({ key }) => {
                if (key === 'profile') navigate('/me/profile');
                if (key === 'signing') navigate('/me/signing');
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
          {meLoading ? <Spin size="large" style={{ display: 'block', marginTop: 120 }} /> : (
          <Suspense fallback={<Spin size="large" style={{ display: 'block', marginTop: 120 }} />}><Outlet /></Suspense>
        )}
        </Content>
      </Layout>
    </Layout>
  );
}
