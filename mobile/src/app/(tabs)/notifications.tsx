import { useInfiniteQuery, useMutation, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from '@/api/client';
import { Button, Card, Empty, ErrorText, Loading, Row, Screen, Tag } from '@/components/ui';
import { formatDateTime } from '@/lib/dates';
import { vi } from '@/i18n/vi';

const PAGE = 30;

/** Thông báo của tôi (FR-EML-012): mới nhất trước, đánh dấu đã đọc. Nội dung chi tiết chỉ xem trong app (thông báo đẩy chỉ là câu chung). */
export default function NotificationsScreen() {
  const queryClient = useQueryClient();
  const list = useInfiniteQuery({
    queryKey: ['notifications', 'list'],
    initialPageParam: 1,
    queryFn: ({ pageParam }) => unwrap(api.GET('/api/v1/Notification', { params: { query: { Page_Number: pageParam, Page_Size: PAGE } } })),
    getNextPageParam: (last) => (last.pageNumber * last.pageSize < last.totalCount ? last.pageNumber + 1 : undefined),
  });
  const markRead = useMutation({
    mutationFn: (id: string) => unwrap(api.POST('/api/v1/Notification/{id}/Read', { params: { path: { id } } })),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['notifications'] }),
  });
  const items = list.data?.pages.flatMap((p) => p.items) ?? [];

  return (
    <Screen refreshing={list.isRefetching} onRefresh={() => void list.refetch()}>
      <Card>
        {list.isLoading && <Loading />}
        <ErrorText error={list.error ?? markRead.error} />
        {!list.isLoading && items.length === 0 && <Empty text={vi.notifications.none} />}
        {items.map((n) => (
          <Row
            key={n.id}
            testID={`notification-${n.id}`}
            title={n.title}
            subtitle={formatDateTime(n.createdAt)}
            onPress={n.readAt ? undefined : () => markRead.mutate(n.id)}
            right={n.readAt ? undefined : <Tag text={vi.notifications.unread} tone="warning" />}
          />
        ))}
        {list.hasNextPage && <Button title={vi.common.loading.replace('…', '')} onPress={() => void list.fetchNextPage()} loading={list.isFetchingNextPage} />}
      </Card>
    </Screen>
  );
}
