import { BellOutlined } from '@ant-design/icons';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { App, Badge, Button, Card, Checkbox, Input, Space, Table, Typography } from 'antd';
import { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { vi } from '@/i18n/vi';
import { formatDateTime } from '@/shared/dates';
import { resourceHref } from '@/shared/resourceLinks';
import { useListState } from '@/shared/useListState';
import { useUrlFilters } from '@/shared/urlFilters';

type Notification = Schemas['MyNotificationDto'];

/** FR-EML-012: mở thông báo – kiểm tra quyền hiện tại với hồ sơ nguồn rồi điều hướng; đánh dấu đã đọc. */
function useOpenNotification() {
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { message } = App.useApp();
  return async (n: Notification) => {
    try {
      if (!n.readAt) {
        await unwrap(api.POST('/api/v1/Notification/{id}/Read', { params: { path: { id: n.id } }, headers: ifMatch(n.rowVersion) }));
        await queryClient.invalidateQueries({ queryKey: ['notification'] });
      }
      const target = await unwrap(api.GET('/api/v1/Notification/{id}/Open', { params: { path: { id: n.id } } }));
      const href = resourceHref(target.sourceType, target.sourceId);
      if (!target.canOpen) message.warning(vi.eml.cannotOpen);
      else if (href) navigate(href);
    } catch (e) {
      message.error(errorMessage(e));
    }
  };
}

export function NotificationsPage() {
  const list = useListState();
  const url = useUrlFilters();
  const [unreadOnly, setUnreadOnly] = useState(() => url.flag('Unread_Only'));
  const open = useOpenNotification();
  const q = useQuery({
    queryKey: ['notification', 'list', list.query, unreadOnly],
    queryFn: () => unwrap(api.GET('/api/v1/Notification', { params: { query: { ...list.query, ...(unreadOnly ? { Unread_Only: true } : {}) } } })),
  });
  return (
    <Card title={vi.nav2.notifications} extra={<Button onClick={() => void q.refetch()}>{vi.common.reload}</Button>}>
      <Space wrap style={{ marginBottom: 12 }}>
        <Input.Search allowClear placeholder={vi.common.searchTitle} onSearch={list.setSearch} style={{ width: 260 }} />
        <Checkbox checked={unreadOnly} onChange={(e) => { setUnreadOnly(e.target.checked); list.resetPage(); }}>{vi.eml.unreadOnly}</Checkbox>
      </Space>
      <Table<Notification>
        rowKey="id"
        loading={q.isFetching}
        dataSource={q.data?.items ?? []}
        pagination={list.pagination(q.data)}
        columns={[
          {
            title: vi.common.name,
            dataIndex: 'title',
            render: (t: string, n) => (n.readAt ? t : <Typography.Text strong>{t}</Typography.Text>),
          },
          { title: vi.approval.resourceType, dataIndex: 'sourceType', width: 180, render: (s: string) => vi.approval.resourceTypes[s] ?? s },
          { title: vi.common.createdAt, dataIndex: 'createdAt', width: 150, render: formatDateTime },
          { title: '', width: 90, render: (_, n) => <Button size="small" onClick={() => void open(n)}>{vi.shared.open}</Button> },
        ]}
      />
    </Card>
  );
}

/** Chuông thông báo trên thanh tiêu đề: số chưa đọc, bấm để xem danh sách. */
export function NotificationBell({ to = '/notifications' }: { to?: string } = {}) {
  const navigate = useNavigate();
  const q = useQuery({
    queryKey: ['notification', 'unreadCount'],
    queryFn: () => unwrap(api.GET('/api/v1/Notification', { params: { query: { Unread_Only: true, Page_Size: 1 } } })),
    refetchInterval: 60_000,
    retry: false,
  });
  if (q.isError) return null;
  return (
    <Badge count={q.data?.totalCount ?? 0} size="small" offset={[-4, 4]}>
      <Button type="text" icon={<BellOutlined />} aria-label={vi.nav2.notifications} onClick={() => navigate(to)} />
    </Badge>
  );
}
