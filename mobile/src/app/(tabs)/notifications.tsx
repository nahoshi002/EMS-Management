import { useInfiniteQuery, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Pressable, ScrollView, StyleSheet, Text, View } from 'react-native';
import { api, unwrap } from '@/api/client';
import { Button, Card, Empty, ErrorText, Loading, Screen, colors } from '@/components/ui';
import { formatDateTime, formatRelative } from '@/lib/dates';
import { vi } from '@/i18n/vi';

const PAGE = 30;

/** Nhóm thông báo theo thứ tự cố định (máy chủ: NotificationCategories) – nhãn chữ + màu nhận diện, giống bản web. */
const CATEGORIES = ['Case', 'Document', 'Personnel', 'Schedule', 'Equipment', 'Other'] as const;
const CATEGORY_COLOR: Record<string, string> = {
  Case: '#d4380d', Document: '#1765ad', Personnel: '#722ed1', Schedule: '#08979c', Equipment: '#ad6800', Other: '#6b7280',
};
const colorOf = (c: string) => CATEGORY_COLOR[c] ?? CATEGORY_COLOR.Other;
const labelOf = (c: string) => vi.notifications.categories[c] ?? vi.notifications.categories.Other;

/**
 * Thông báo của tôi (FR-EML-012): mới nhất trước; lọc Tất cả/Chưa đọc và theo nhóm; chưa đọc nền xanh nhạt + chữ đậm + chấm xanh,
 * chạm để đánh dấu đã đọc; đánh dấu tất cả. Nội dung chi tiết chỉ xem trong app (thông báo đẩy chỉ là câu chung).
 */
export default function NotificationsScreen() {
  const queryClient = useQueryClient();
  const [unreadOnly, setUnreadOnly] = useState(false);
  const [category, setCategory] = useState<string | undefined>();
  const summary = useQuery({ queryKey: ['notifications', 'summary'], queryFn: () => unwrap(api.GET('/api/v1/Notification/Summary')) });
  const list = useInfiniteQuery({
    queryKey: ['notifications', 'list', unreadOnly, category],
    initialPageParam: 1,
    queryFn: ({ pageParam }) =>
      unwrap(api.GET('/api/v1/Notification', {
        params: { query: { Page_Number: pageParam, Page_Size: PAGE, ...(unreadOnly ? { Unread_Only: true } : {}), ...(category ? { Category: category } : {}) } },
      })),
    getNextPageParam: (last) => (last.pageNumber * last.pageSize < last.totalCount ? last.pageNumber + 1 : undefined),
  });
  const invalidate = () => queryClient.invalidateQueries({ queryKey: ['notifications'] });
  const markRead = useMutation({
    mutationFn: (id: string) => unwrap(api.POST('/api/v1/Notification/{id}/Read', { params: { path: { id } } })),
    onSuccess: invalidate,
  });
  const markAll = useMutation({
    mutationFn: () => unwrap(api.POST('/api/v1/Notification/Read_All', { params: { query: category ? { Category: category } : {} } })),
    onSuccess: invalidate,
  });
  const items = list.data?.pages.flatMap((p) => p.items) ?? [];
  const unread = summary.data?.unread ?? 0;
  const byCategory = summary.data?.unreadByCategory ?? {};
  const pending = category ? (byCategory[category] ?? 0) : unread;

  const chip = (key: string | undefined, label: string, count: number, color: string = colors.primary) => {
    const selected = category === key;
    return (
      <Pressable
        key={key ?? 'all'}
        testID={`notification-category-${key ?? 'all'}`}
        accessibilityRole="button"
        accessibilityState={{ selected }}
        onPress={() => setCategory(key)}
        style={[styles.chip, { borderColor: selected ? color : colors.border, backgroundColor: selected ? `${color}1a` : colors.card }]}
      >
        <Text style={[styles.chipText, { color: selected ? color : colors.text }]}>{count > 0 ? `${label} ${count > 99 ? '99+' : count}` : label}</Text>
      </Pressable>
    );
  };

  return (
    <Screen refreshing={list.isRefetching} onRefresh={() => { void list.refetch(); void summary.refetch(); }}>
      <Card
        title={unread > 0 ? `${vi.notifications.title} · ${vi.notifications.unreadCount(unread)}` : vi.notifications.title}
        right={
          <Button title={category ? vi.notifications.markCategoryRead : vi.notifications.markAllRead} disabled={pending === 0}
            loading={markAll.isPending} onPress={() => markAll.mutate()} testID="notification-mark-all" />
        }
      >
        <View style={styles.toggle}>
          {[false, true].map((u) => (
            <Pressable key={String(u)} accessibilityRole="button" accessibilityState={{ selected: unreadOnly === u }} onPress={() => setUnreadOnly(u)}
              style={[styles.toggleItem, unreadOnly === u && styles.toggleSelected]}>
              <Text style={[styles.toggleText, unreadOnly === u && { color: colors.primary, fontWeight: '600' }]}>
                {u ? (unread > 0 ? `${vi.notifications.unread} (${unread})` : vi.notifications.unread) : vi.notifications.all}
              </Text>
            </Pressable>
          ))}
        </View>
        <ScrollView horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={styles.chips}>
          {chip(undefined, vi.notifications.all, 0)}
          {CATEGORIES.map((c) => chip(c, vi.notifications.categoriesShort[c], byCategory[c] ?? 0, colorOf(c)))}
        </ScrollView>
        {list.isLoading && <Loading />}
        <ErrorText error={list.error ?? markRead.error ?? markAll.error} />
        {!list.isLoading && items.length === 0 && <Empty text={unreadOnly ? vi.notifications.noneUnread : vi.notifications.none} />}
        {items.map((n) => {
          const isUnread = !n.readAt;
          const color = colorOf(n.category);
          const body = (
            <View style={[styles.item, isUnread && styles.itemUnread]}>
              <View style={[styles.badge, { backgroundColor: `${color}1a` }]}>
                <Text style={[styles.badgeText, { color }]}>{vi.notifications.categoriesShort[n.category]?.[0] ?? '•'}</Text>
              </View>
              <View style={{ flex: 1 }}>
                <Text style={[styles.title, isUnread ? styles.titleUnread : styles.titleRead]} numberOfLines={3}>{n.title}</Text>
                <Text style={styles.meta}>
                  {labelOf(n.category)} · {formatRelative(n.createdAt)}{isUnread ? '' : ` · ${vi.notifications.read}`}
                </Text>
              </View>
              {isUnread && <View style={styles.dot} accessibilityLabel={vi.notifications.unread} />}
            </View>
          );
          return isUnread ? (
            <Pressable key={n.id} testID={`notification-${n.id}`} accessibilityRole="button" accessibilityHint={vi.notifications.markRead}
              accessibilityLabel={`${vi.notifications.unread}: ${n.title}, ${formatDateTime(n.createdAt)}`} onPress={() => markRead.mutate(n.id)}>
              {body}
            </Pressable>
          ) : (
            <View key={n.id} testID={`notification-${n.id}`}>{body}</View>
          );
        })}
        {list.hasNextPage && <Button title={vi.notifications.more} onPress={() => void list.fetchNextPage()} loading={list.isFetchingNextPage} />}
      </Card>
    </Screen>
  );
}

const styles = StyleSheet.create({
  toggle: { flexDirection: 'row', backgroundColor: colors.background, borderRadius: 8, padding: 3, marginTop: 10 },
  toggleItem: { flex: 1, alignItems: 'center', paddingVertical: 7, borderRadius: 6 },
  toggleSelected: { backgroundColor: colors.card },
  toggleText: { fontSize: 14, color: colors.text },
  chips: { gap: 6, paddingVertical: 10 },
  chip: { borderWidth: 1, borderRadius: 14, paddingHorizontal: 10, paddingVertical: 5 },
  chipText: { fontSize: 13 },
  item: {
    flexDirection: 'row', alignItems: 'flex-start', gap: 10, paddingVertical: 10, paddingHorizontal: 8,
    borderBottomWidth: StyleSheet.hairlineWidth, borderBottomColor: colors.border, borderLeftWidth: 3, borderLeftColor: 'transparent',
  },
  itemUnread: { backgroundColor: '#eaf2fc', borderLeftColor: colors.primary },
  badge: { width: 32, height: 32, borderRadius: 16, alignItems: 'center', justifyContent: 'center' },
  badgeText: { fontSize: 14, fontWeight: '700' },
  title: { fontSize: 15, lineHeight: 21 },
  titleUnread: { color: colors.text, fontWeight: '600' },
  titleRead: { color: colors.muted },
  meta: { fontSize: 12, color: colors.muted, marginTop: 3 },
  dot: { width: 9, height: 9, borderRadius: 5, backgroundColor: colors.primary, marginTop: 6 },
});
