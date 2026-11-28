import { CheckOutlined, ReloadOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { Badge, Button, Card, Input, Segmented, Select, Space, Table, Tooltip, Typography, theme } from 'antd';
import { useState } from 'react';
import { api, unwrap } from '@/api/client';
import { vi } from '@/i18n/vi';
import { formatDateTime, formatRelative } from '@/shared/dates';
import { useListState } from '@/shared/useListState';
import { useUrlFilters } from '@/shared/urlFilters';
import {
  CategoryIcon,
  CategoryTag,
  NOTIFICATION_CATEGORIES,
  categoryLabel,
  useMarkAllNotificationsRead,
  useMarkNotificationRead,
  useOpenNotification,
  type Notification,
} from './NotificationCenter';
import { AdvancedSearch } from '@/shared/columnFilters';

/** FR-EML-012: thông báo của tôi – lọc chưa đọc/nhóm, chưa đọc nền xanh nhạt + chữ đậm, bấm dòng để mở hồ sơ nguồn. */
export function NotificationsPage() {
  const { token } = theme.useToken();
  const list = useListState();
  const url = useUrlFilters();
  const [unreadOnly, setUnreadOnly] = useState(() => url.flag('Unread_Only'));
  const [category, setCategory] = useState<string | undefined>(() => url.get('Category') ?? undefined);
  const open = useOpenNotification();
  const markRead = useMarkNotificationRead();
  const markAll = useMarkAllNotificationsRead();
  const summary = useQuery({ queryKey: ['notification', 'summary'], queryFn: () => unwrap(api.GET('/api/v1/Notification/Summary')) });
  const q = useQuery({
    queryKey: ['notification', 'list', list.query, unreadOnly, category],
    queryFn: () =>
      unwrap(api.GET('/api/v1/Notification', {
        params: { query: { ...list.query, ...(unreadOnly ? { Unread_Only: true } : {}), ...(category ? { Category: category } : {}) } },
      })),
  });
  const byCategory = summary.data?.unreadByCategory ?? {};
  const pending = category ? (byCategory[category] ?? 0) : (summary.data?.unread ?? 0);
  return (
    <Card
      title={vi.nav2.notifications}
      extra={
        <Space>
          <Button icon={<CheckOutlined />} disabled={pending === 0} loading={markAll.isPending} onClick={() => markAll.mutate(category)}>
            {category ? vi.notify.markCategoryRead : vi.notify.markAllRead}
          </Button>
          <Button icon={<ReloadOutlined />} onClick={() => void q.refetch()}>{vi.common.reload}</Button>
        </Space>
      }
    >
      <Space wrap style={{ marginBottom: 16 }}>
        <Input.Search allowClear placeholder={vi.common.searchTitle} onSearch={list.setSearch} style={{ width: 260 }} />
        <AdvancedSearch fields={q.data?.fields} filters={list.filters} setFilters={list.setFilters} labels={list.labels} scope={window.location.pathname} />
        <Segmented
          value={unreadOnly ? 'unread' : 'all'}
          onChange={(v) => { setUnreadOnly(v === 'unread'); list.resetPage(); }}
          options={[
            { value: 'all', label: vi.notify.all },
            { value: 'unread', label: summary.data?.unread ? `${vi.notify.unread} (${summary.data.unread})` : vi.notify.unread },
          ]}
        />
        <Select
          allowClear
          placeholder={vi.notify.allCategories}
          aria-label={vi.notify.category}
          value={category}
          onChange={(v?: string) => { setCategory(v); list.resetPage(); }}
          style={{ width: 240 }}
          options={NOTIFICATION_CATEGORIES.map((c) => ({
            value: c,
            label: (
              <Space size={6}>
                <CategoryIcon category={c} size={20} />
                {categoryLabel(c)}
                {(byCategory[c] ?? 0) > 0 && <Badge count={byCategory[c]} size="small" color={token.colorPrimary} />}
              </Space>
            ),
          }))}
        />
      </Space>
      <Table<Notification>
        rowKey="id"
        loading={q.isFetching}
        dataSource={q.data?.items ?? []}
        pagination={list.pagination(q.data)}
        onRow={(n) => ({
          onClick: () => void open(n),
          style: { cursor: 'pointer', background: n.readAt ? undefined : token.colorPrimaryBg },
          'data-unread': !n.readAt,
        } as React.HTMLAttributes<HTMLElement>)}
        columns={list.columns([
          {
            title: vi.notify.content,
            dataIndex: 'title',
            render: (t: string, n) => (
              <Space align="start" size={10}>
                <span
                  aria-hidden
                  style={{ display: 'inline-block', width: 8, height: 8, borderRadius: '50%', marginTop: 7, background: n.readAt ? 'transparent' : token.colorPrimary }}
                />
                <Typography.Text strong={!n.readAt} type={n.readAt ? 'secondary' : undefined}>{t}</Typography.Text>
              </Space>
            ),
          },
          { title: vi.notify.category, dataIndex: 'category', width: 200, render: (c: string) => <CategoryTag category={c} /> },
          {
            title: vi.common.createdAt,
            dataIndex: 'createdAt',
            width: 160,
            render: (v: string) => <Tooltip title={formatDateTime(v)}>{formatRelative(v)}</Tooltip>,
          },
          {
            title: vi.common.status,
            width: 150,
            render: (_, n) =>
              n.readAt ? (
                <Typography.Text type="secondary">{vi.notify.read}</Typography.Text>
              ) : (
                <Button
                  size="small"
                  icon={<CheckOutlined />}
                  onClick={(e) => { e.stopPropagation(); markRead.mutate(n); }}
                >
                  {vi.notify.markRead}
                </Button>
              ),
          },
        ], q.data)}
      />
    </Card>
  );
}
