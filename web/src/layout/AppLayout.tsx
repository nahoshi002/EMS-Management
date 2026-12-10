import { DownOutlined, IdcardOutlined, KeyOutlined, LogoutOutlined, SafetyCertificateOutlined, UserOutlined } from '@ant-design/icons';
import { Avatar, Dropdown, Layout, Menu, Space, Spin, Typography, type MenuProps } from 'antd';
import { useEffect, useMemo, useState, Suspense } from 'react';
import { Navigate, Outlet, useLocation, useNavigate } from 'react-router-dom';
import { useAuth } from '@/auth/AuthContext';
import { changePasswordUrl } from '@/auth/oidc';
import { NotificationBell } from '@/features/eml/NotificationCenter';
import { isGroup, SECTION_LABEL, visibleNav, type NavItem, type NavSection } from './nav';
import { isPortalUser } from './portalUser';
import { EmployeeAvatar } from '@/shared/EmployeePhoto';
import { tx } from '@/i18n';
import { LanguageSwitch } from '@/shared/LanguageSwitch';
import { ThemeSwitch } from '@/shared/ThemeMode';
import { AssistantChat } from '@/features/assistant/AssistantChat';

const { Header, Sider, Content } = Layout;

/**
 * Khung trang nội bộ. Giao diện 2026-12-06: menu trái dải navy #1F4E79 (mục đang chọn có vạch đồng), thanh trên cùng mờ nền,
 * tiêu đề trang hai dòng (nhóm / trang), nội dung hiện dần khi chuyển trang. Kiểu nằm ở global.css (.ems-sider, .ems-header, .ems-page).
 */
export function AppLayout() {
  const { me, meLoading, canAny, logout, isOidcSession } = useAuth();
  const navigate = useNavigate();
  const location = useLocation();
  const [collapsed, setCollapsed] = useState(false);

  const items = useMemo(() => visibleNav(canAny), [canAny]);

  // Mục cùng khu (Nghiệp vụ / Báo cáo / Quản trị) gom dưới một tiêu đề nhóm; khu "việc của tôi" trên cùng không có tiêu đề.
  const menuItems: MenuProps['items'] = useMemo(() => {
    const toMenu = (item: NavItem) =>
      isGroup(item)
        ? { key: item.key, icon: item.icon, label: item.label, children: item.children.map((c) => ({ key: c.path, icon: c.icon, label: c.label })) }
        : { key: item.path, icon: item.icon, label: item.label };
    const result: NonNullable<MenuProps['items']> = [];
    let current = null as { section: NavSection; children: ReturnType<typeof toMenu>[] } | null;
    for (const item of items) {
      if (!item.section) {
        current = null;
        result.push(toMenu(item));
        continue;
      }
      if (current?.section !== item.section) {
        current = { section: item.section, children: [] };
        result.push({ type: 'group', key: `section-${item.section}`, label: SECTION_LABEL[item.section](), children: current.children });
      }
      current.children.push(toMenu(item));
    }
    return result;
  }, [items]);

  const selected = useMemo(() => {
    const leaves = items.flatMap((i) => (isGroup(i) ? i.children : [i])).map((l) => l.path);
    const match = leaves
      .filter((p) => (p === '/' ? location.pathname === '/' : location.pathname.startsWith(p)))
      .sort((a, b) => b.length - a.length)[0];
    return match ? [match] : [];
  }, [items, location.pathname]);

  // Tên trang hiện tại cho thanh tiêu đề: nhóm (dòng nhỏ) + trang (rà soát giao diện 2026-11-22).
  const current = useMemo(() => {
    for (const i of items) {
      if (isGroup(i)) {
        const leaf = i.children.find((c) => selected.includes(c.path));
        if (leaf) return { group: i.label, page: leaf.label };
      } else if (selected.includes(i.path)) return { group: null, page: i.label };
    }
    return null;
  }, [items, selected]);

  // Nhóm chứa trang đang mở luôn được mở ra (kể cả khi vào thẳng bằng đường dẫn hoặc bấm từ trang tổng quan); nhóm khác giữ như người dùng để.
  const currentGroup = items.filter(isGroup).find((g) => g.children.some((c) => selected.includes(c.path)))?.key;
  const [openKeys, setOpenKeys] = useState<string[]>(() => (currentGroup ? [currentGroup] : []));
  useEffect(() => {
    if (currentGroup) setOpenKeys((keys) => (keys.includes(currentGroup) ? keys : [...keys, currentGroup]));
  }, [currentGroup]);

  // Tài khoản đối tác (cổng EXT) không dùng giao diện nội bộ.
  if (me && isPortalUser(me.type)) return <Navigate to="/portal" replace />;

  return (
    // Khung cố định theo chiều cao màn hình: menu trái và nội dung chính cuộn độc lập (logo, thanh tiêu đề luôn hiển thị).
    <Layout style={{ height: '100vh', overflow: 'hidden' }}>
      <Sider className="ems-sider" collapsible collapsed={collapsed} onCollapse={setCollapsed} breakpoint="lg" width={256} style={{ height: '100vh' }}>
        <div style={{ display: 'flex', flexDirection: 'column', height: '100%' }}>
          <div
            style={{
              height: 60,
              flex: '0 0 auto',
              display: 'flex',
              alignItems: 'center',
              justifyContent: collapsed ? 'center' : 'flex-start',
              gap: 12,
              padding: collapsed ? 0 : '0 20px',
              color: '#fff',
              borderBottom: '1px solid rgba(255,255,255,0.08)',
              cursor: 'pointer',
            }}
            title={tx.app.name}
            onClick={() => navigate('/')}
          >
            <span className="ems-logo">{tx.app.shortName}</span>
            {!collapsed && (
              <span style={{ display: 'flex', flexDirection: 'column', lineHeight: 1.25, minWidth: 0 }}>
                <span style={{ fontWeight: 700, fontSize: 15, whiteSpace: 'nowrap', letterSpacing: '-0.01em' }}>{tx.app.brandTitle}</span>
                <span style={{ fontSize: 11, opacity: 0.7, whiteSpace: 'nowrap' }}>{tx.app.brandSubtitle}</span>
              </span>
            )}
          </div>
          <nav aria-label={tx.app.name} style={{ flex: '1 1 auto', minHeight: 0, overflowY: 'auto', overflowX: 'hidden', paddingTop: 8 }}>
            <Menu
              theme="dark"
              mode="inline"
              selectedKeys={selected}
              openKeys={collapsed ? undefined : openKeys}
              onOpenChange={setOpenKeys}
              items={menuItems}
              onClick={(e) => navigate(e.key)}
            />
          </nav>
        </div>
      </Sider>
      <Layout style={{ height: '100vh', overflow: 'hidden' }}>
        <Header
          className="ems-header"
          style={{ flex: '0 0 auto', display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 16, zIndex: 2 }}
        >
          <div style={{ minWidth: 0, overflow: 'hidden', display: 'flex', flexDirection: 'column', justifyContent: 'center' }}>
            {current?.group && <span className="ems-header-crumb" style={{ whiteSpace: 'nowrap' }}>{current.group}</span>}
            {current && <span className="ems-header-title" style={{ whiteSpace: 'nowrap', overflow: 'hidden', textOverflow: 'ellipsis' }}>{current.page}</span>}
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
                  { type: 'divider' as const },
                  { key: 'logout', icon: <LogoutOutlined />, label: tx.auth.signOut, danger: true },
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
              <span className="ems-user-chip">
                {me?.employeeId ? <EmployeeAvatar size="small" path="/api/v1/My_Profile/Photo" alt={me.loginName} /> : <Avatar size="small" icon={<UserOutlined />} />}
                <Typography.Text strong>{me?.loginName ?? '…'}</Typography.Text>
                <DownOutlined style={{ fontSize: 10, opacity: 0.6 }} aria-hidden />
              </span>
            </Dropdown>
          </Space>
        </Header>
        <Content style={{ flex: '1 1 auto', minHeight: 0, overflowY: 'auto', padding: 24 }}>
          {meLoading ? <Spin size="large" style={{ display: 'block', marginTop: 120 }} /> : (
            <Suspense fallback={<Spin size="large" style={{ display: 'block', marginTop: 120 }} />}>
              {/* Đổi key theo đường dẫn → nội dung trang mới hiện dần (tắt khi người dùng chọn giảm chuyển động). */}
              <div className="ems-page" key={location.pathname}><Outlet /></div>
            </Suspense>
          )}
        </Content>
        {/* Trợ lý AI (2026-12-10): nút nổi – chỉ hiện khi máy chủ báo bật cho tài khoản này. */}
        {!meLoading && <AssistantChat />}
      </Layout>
    </Layout>
  );
}
