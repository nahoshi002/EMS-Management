import {
  BellOutlined,
  CheckOutlined,
  CustomerServiceOutlined,
  FileTextOutlined,
  ScheduleOutlined,
  TeamOutlined,
  ToolOutlined,
} from '@ant-design/icons';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { App, Badge, Button, Empty, Popover, Segmented, Spin, Tag, Tooltip, Typography, theme } from 'antd';
import { useState, type ReactNode } from 'react';
import { useNavigate } from 'react-router-dom';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { formatDateTime, formatRelative } from '@/shared/dates';
import { resourceHref } from '@/shared/resourceLinks';
import { tx } from '@/i18n';

export type Notification = Schemas['MyNotificationDto'];
export type NotificationVariant = 'staff' | 'portal';

/** Nhóm thông báo theo thứ tự cố định (máy chủ: NotificationCategories) – mỗi nhóm một biểu tượng + nhãn, màu chỉ để nhận nhanh. */
export const NOTIFICATION_CATEGORIES = ['Case', 'Document', 'Personnel', 'Schedule', 'Equipment', 'Other'] as const;

const CATEGORY_META: Record<string, { icon: ReactNode; color: string }> = {
  Case: { icon: <CustomerServiceOutlined />, color: '#d4380d' },
  Document: { icon: <FileTextOutlined />, color: 'var(--ems-primary)' },
  Personnel: { icon: <TeamOutlined />, color: '#722ed1' },
  Schedule: { icon: <ScheduleOutlined />, color: '#08979c' },
  Equipment: { icon: <ToolOutlined />, color: '#ad6800' },
  Other: { icon: <BellOutlined />, color: '#6b7280' },
};

const metaOf = (category: string) => CATEGORY_META[category] ?? CATEGORY_META.Other;
export const categoryLabel = (category: string) => tx.notify.categories[category] ?? tx.notify.categories.Other;

/** Biểu tượng tròn của nhóm (nền nhạt cùng tông). */
export function CategoryIcon({ category, size = 34 }: { category: string; size?: number }) {
  const { icon, color } = metaOf(category);
  return (
    <span
      aria-hidden
      style={{
        flex: '0 0 auto',
        width: size,
        height: size,
        borderRadius: '50%',
        display: 'inline-flex',
        alignItems: 'center',
        justifyContent: 'center',
        color,
        background: `${color}1a`,
        fontSize: size * 0.47,
      }}
    >
      {icon}
    </span>
  );
}

/** Nhãn nhóm: biểu tượng + chữ (không chỉ dựa vào màu). */
export function CategoryTag({ category }: { category: string }) {
  const { icon, color } = metaOf(category);
  return (
    <Tag icon={icon} style={{ color, background: `${color}14`, borderColor: `${color}40`, marginInlineEnd: 0 }}>
      {categoryLabel(category)}
    </Tag>
  );
}

function useInvalidateNotifications() {
  const queryClient = useQueryClient();
  return () => queryClient.invalidateQueries({ queryKey: ['notification'] });
}

/** Đánh dấu một thông báo đã đọc (không mở hồ sơ). */
export function useMarkNotificationRead() {
  const invalidate = useInvalidateNotifications();
  const { message } = App.useApp();
  return useMutation({
    mutationFn: (n: Notification) =>
      unwrap(api.POST('/api/v1/Notification/{id}/Read', { params: { path: { id: n.id } }, headers: ifMatch(n.rowVersion) })),
    onSuccess: () => invalidate(),
    onError: (e) => message.error(errorMessage(e)),
  });
}

/** Đánh dấu đã đọc mọi thông báo chưa đọc (cả nhóm nếu truyền nhóm). */
export function useMarkAllNotificationsRead() {
  const invalidate = useInvalidateNotifications();
  const { message } = App.useApp();
  return useMutation({
    mutationFn: (category?: string) =>
      unwrap(api.POST('/api/v1/Notification/Read_All', { params: { query: category ? { Category: category } : {} } })),
    onSuccess: (count) => {
      message.success(tx.notify.markedAll(count));
      void invalidate();
    },
    onError: (e) => message.error(errorMessage(e)),
  });
}

/**
 * FR-EML-012: mở thông báo – đánh dấu đã đọc rồi kiểm tra quyền hiện tại với hồ sơ nguồn và điều hướng tới hồ sơ đó (đọc chi tiết).
 * Cổng khách hàng chỉ có hồ sơ khiếu nại của chính khách hàng.
 */
export function useOpenNotification(variant: NotificationVariant = 'staff') {
  const navigate = useNavigate();
  const invalidate = useInvalidateNotifications();
  const { message } = App.useApp();
  return async (n: Notification) => {
    try {
      if (!n.readAt) {
        await unwrap(api.POST('/api/v1/Notification/{id}/Read', { params: { path: { id: n.id } }, headers: ifMatch(n.rowVersion) }));
        await invalidate();
      }
      if (variant === 'portal') {
        if (n.sourceType === 'Portal_Case') navigate(`/portal/cases/${n.sourceId}`);
        return;
      }
      const target = await unwrap(api.GET('/api/v1/Notification/{id}/Open', { params: { path: { id: n.id } } }));
      const href = resourceHref(target.sourceType, target.sourceId);
      if (!target.canOpen) message.warning(tx.eml.cannotOpen);
      else if (href) navigate(href);
      else message.info(tx.notify.noSourcePage);
    } catch (e) {
      message.error(errorMessage(e));
    }
  };
}

/**
 * Một dòng thông báo thu gọn: biểu tượng nhóm, tiêu đề tối đa 2 dòng, nhóm · thời gian tương đối.
 * Chưa đọc: nền xanh nhạt, chữ đậm, chấm xanh và nút "đánh dấu đã đọc"; đã đọc: nền trắng, chữ nhạt.
 */
export function NotificationItem({ n, onOpen, onMarkRead, showCategory = true }: {
  n: Notification;
  onOpen: (n: Notification) => void;
  onMarkRead?: (n: Notification) => void;
  showCategory?: boolean;
}) {
  const { token } = theme.useToken();
  const [hover, setHover] = useState(false);
  const unread = !n.readAt;
  const background = hover ? (unread ? token.colorPrimaryBgHover : token.colorFillQuaternary) : unread ? token.colorPrimaryBg : 'transparent';
  return (
    <div
      role="button"
      tabIndex={0}
      data-notification={n.id}
      data-unread={unread}
      aria-label={`${unread ? `${tx.notify.unread}: ` : ''}${n.title}`}
      onClick={() => onOpen(n)}
      onKeyDown={(e) => { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); onOpen(n); } }}
      onMouseEnter={() => setHover(true)}
      onMouseLeave={() => setHover(false)}
      style={{
        display: 'flex',
        gap: 12,
        alignItems: 'flex-start',
        padding: '10px 16px',
        cursor: 'pointer',
        background,
        borderInlineStart: `3px solid ${unread ? token.colorPrimary : 'transparent'}`,
        borderBottom: `1px solid ${token.colorSplit}`,
        transition: 'background 0.15s',
      }}
    >
      <CategoryIcon category={n.category} />
      <div style={{ flex: 1, minWidth: 0 }}>
        <Typography.Paragraph
          ellipsis={{ rows: 2, tooltip: n.title }}
          style={{ margin: 0, lineHeight: 1.45, fontWeight: unread ? 600 : 400, color: unread ? token.colorText : token.colorTextSecondary }}
        >
          {n.title}
        </Typography.Paragraph>
        <div style={{ fontSize: 12, color: token.colorTextTertiary, marginTop: 2 }}>
          {showCategory && <>{categoryLabel(n.category)} · </>}
          <span title={formatDateTime(n.createdAt)}>{formatRelative(n.createdAt)}</span>
          {!unread && <> · {tx.notify.read}</>}
        </div>
      </div>
      {unread && (
        <div style={{ display: 'flex', flexDirection: 'column', alignItems: 'center', gap: 4 }}>
          <span aria-hidden style={{ width: 8, height: 8, borderRadius: '50%', background: token.colorPrimary, marginTop: 6 }} />
          {onMarkRead && (
            <Tooltip title={tx.notify.markRead}>
              <Button
                type="text"
                size="small"
                icon={<CheckOutlined />}
                aria-label={tx.notify.markRead}
                onClick={(e) => { e.stopPropagation(); onMarkRead(n); }}
              />
            </Tooltip>
          )}
        </div>
      )}
    </div>
  );
}

const POPOVER_SIZE = 10;

/** Nội dung popup: lọc Tất cả/Chưa đọc + nhóm, danh sách thu gọn 10 thông báo mới nhất, đánh dấu tất cả đã đọc, xem tất cả. */
function NotificationPanel({ variant, unreadByCategory, unread, onClose }: {
  variant: NotificationVariant;
  unreadByCategory: Record<string, number>;
  unread: number;
  onClose: () => void;
}) {
  const { token } = theme.useToken();
  const navigate = useNavigate();
  const [view, setView] = useState<'all' | 'unread'>('all');
  const [category, setCategory] = useState<string | undefined>();
  const openItem = useOpenNotification(variant);
  const markRead = useMarkNotificationRead();
  const markAll = useMarkAllNotificationsRead();
  const list = useQuery({
    queryKey: ['notification', 'popover', view, category],
    queryFn: () =>
      unwrap(api.GET('/api/v1/Notification', {
        params: { query: { Page_Size: POPOVER_SIZE, ...(view === 'unread' ? { Unread_Only: true } : {}), ...(category ? { Category: category } : {}) } },
      })),
  });
  const pending = category ? (unreadByCategory[category] ?? 0) : unread;
  const items = list.data?.items ?? [];
  const chip = (key: string | undefined, label: ReactNode, count: number) => (
    <Tag.CheckableTag
      key={key ?? 'all'}
      checked={category === key}
      onChange={() => setCategory(key)}
      style={{ marginInlineEnd: 0, border: `1px solid ${category === key ? token.colorPrimary : token.colorBorderSecondary}` }}
    >
      {label}
      {count > 0 && <span style={{ marginInlineStart: 4, fontWeight: 600 }}>{count > 99 ? '99+' : count}</span>}
    </Tag.CheckableTag>
  );
  return (
    <div style={{ width: 400, maxWidth: 'calc(100vw - 32px)' }} data-testid="notification-panel">
      <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', padding: '12px 16px 8px' }}>
        <div>
          <Typography.Text strong style={{ fontSize: 15 }}>{tx.notify.title}</Typography.Text>
          {unread > 0 && <Typography.Text type="secondary" style={{ marginInlineStart: 8, fontSize: 12 }}>{tx.notify.unreadCount(unread)}</Typography.Text>}
        </div>
        <Button
          type="link"
          size="small"
          icon={<CheckOutlined />}
          disabled={pending === 0}
          loading={markAll.isPending}
          onClick={() => markAll.mutate(category)}
          style={{ paddingInline: 0 }}
        >
          {category ? tx.notify.markCategoryRead : tx.notify.markAllRead}
        </Button>
      </div>
      <div style={{ padding: '0 16px 10px', display: 'flex', flexDirection: 'column', gap: 8 }}>
        <Segmented
          size="small"
          block
          value={view}
          onChange={(v) => setView(v as 'all' | 'unread')}
          options={[
            { value: 'all', label: tx.notify.all },
            { value: 'unread', label: unread > 0 ? `${tx.notify.unread} (${unread})` : tx.notify.unread },
          ]}
        />
        {variant === 'staff' && (
          <div style={{ display: 'flex', flexWrap: 'wrap', gap: 6 }} role="group" aria-label={tx.notify.category}>
            {chip(undefined, tx.notify.all, 0)}
            {NOTIFICATION_CATEGORIES.map((c) => chip(c, <>{metaOf(c).icon} {tx.notify.categoriesShort[c]}</>, unreadByCategory[c] ?? 0))}
          </div>
        )}
      </div>
      <div style={{ maxHeight: 420, overflowY: 'auto', borderTop: `1px solid ${token.colorSplit}` }}>
        {list.isLoading ? (
          <div style={{ padding: 32, textAlign: 'center' }}><Spin /></div>
        ) : items.length === 0 ? (
          <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description={view === 'unread' ? tx.notify.emptyUnread : tx.notify.empty} style={{ padding: '24px 0' }} />
        ) : (
          items.map((n) => (
            <NotificationItem
              key={n.id}
              n={n}
              showCategory={variant === 'staff'}
              onOpen={(x) => { onClose(); void openItem(x); }}
              onMarkRead={(x) => markRead.mutate(x)}
            />
          ))
        )}
      </div>
      <div style={{ borderTop: `1px solid ${token.colorSplit}`, padding: 4, textAlign: 'center' }}>
        <Button type="link" block onClick={() => { onClose(); navigate(variant === 'portal' ? '/portal/notifications' : '/notifications'); }}>
          {tx.notify.viewAll}
        </Button>
      </div>
    </div>
  );
}

/** Chuông thông báo trên thanh tiêu đề: số chưa đọc; bấm mở popup danh sách thu gọn. */
export function NotificationBell({ variant = 'staff' }: { variant?: NotificationVariant }) {
  const [open, setOpen] = useState(false);
  const summary = useQuery({
    queryKey: ['notification', 'summary'],
    queryFn: () => unwrap(api.GET('/api/v1/Notification/Summary')),
    refetchInterval: 60_000,
    retry: false,
  });
  if (summary.isError) return null;
  const unread = summary.data?.unread ?? 0;
  return (
    <Popover
      open={open}
      onOpenChange={setOpen}
      trigger="click"
      placement="bottomRight"
      arrow={false}
      destroyOnHidden
      styles={{ body: { padding: 0 } }}
      content={<NotificationPanel variant={variant} unread={unread} unreadByCategory={summary.data?.unreadByCategory ?? {}} onClose={() => setOpen(false)} />}
    >
      <Badge count={unread} size="small" offset={[-4, 4]} overflowCount={99}>
        <Button
          type="text"
          icon={<BellOutlined style={{ fontSize: 18 }} />}
          aria-label={unread > 0 ? `${tx.nav2.notifications} (${tx.notify.unreadCount(unread)})` : tx.nav2.notifications}
          aria-haspopup="dialog"
          aria-expanded={open}
        />
      </Badge>
    </Popover>
  );
}
