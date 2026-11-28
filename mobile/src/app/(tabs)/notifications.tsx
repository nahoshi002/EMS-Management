import Ionicons from '@expo/vector-icons/Ionicons';
import { useInfiniteQuery, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { router, type Href } from 'expo-router';
import { useState } from 'react';
import { Pressable, ScrollView, StyleSheet, Text, View } from 'react-native';
import { api, unwrap, type Schemas } from '@/api/client';
import { Button, Card, Chip, colors, Empty, ErrorText, Loading, Screen, Segmented, type IconName, SearchBox } from '@/components/ui';
import { formatDateTime, formatRelative } from '@/lib/dates';
import { vi } from '@/i18n/vi';
import { useDebounced } from '@/lib/listSearch';

const PAGE = 30;
type Notification = Schemas['MyNotificationDto'];

/** Nhóm thông báo theo thứ tự cố định (máy chủ: NotificationCategories) – biểu tượng + nhãn chữ + màu nhận diện, giống bản web. */
const CATEGORIES = ['Case', 'Document', 'Personnel', 'Schedule', 'Equipment', 'Other'] as const;
const CATEGORY_META: Record<string, { color: string; icon: IconName }> = {
  Case: { color: '#d4380d', icon: 'headset' },
  Document: { color: '#1765ad', icon: 'document-text' },
  Personnel: { color: '#722ed1', icon: 'people' },
  Schedule: { color: '#08979c', icon: 'calendar' },
  Equipment: { color: '#ad6800', icon: 'construct' },
  Other: { color: '#6b7280', icon: 'notifications' },
};
const metaOf = (c: string) => CATEGORY_META[c] ?? CATEGORY_META.Other;
const labelOf = (c: string) => vi.notifications.categories[c] ?? vi.notifications.categories.Other;

/** Loại hồ sơ nguồn → màn hình trên app (loại không có màn trên app thì chỉ đánh dấu đã đọc; xem chi tiết trên web). */
const SOURCE_ROUTES: Record<string, Href> = {
  Document: '/work',
  Roster: '/time',
  Time_Clock_Device: '/time',
  Attendance: '/time',
  Attendance_Adjustment: '/time',
  Shift_Swap_Request: '/swaps',
  Leave_Request: '/leave',
  Leave_Request_Cancellation: '/leave',
  Equipment: '/equipment',
  Equipment_Disposal: '/equipment',
  Employee_Credential: '/profile',
};
export const routeOfNotification = (sourceType: string): Href | null => SOURCE_ROUTES[sourceType] ?? null;

/**
 * Thông báo của tôi (FR-EML-012): mới nhất trước; lọc Tất cả/Chưa đọc và theo nhóm; chưa đọc nền xanh nhạt + chữ đậm + chấm xanh.
 * Chạm: đánh dấu đã đọc và mở màn liên quan trên app (nếu có); nút ✓ chỉ đánh dấu đã đọc; "Đọc tất cả" (theo nhóm đang lọc).
 */
export default function NotificationsScreen() {
  const queryClient = useQueryClient();
  const [unreadOnly, setUnreadOnly] = useState(false);
  const [category, setCategory] = useState<string | undefined>();
  const [search, setSearch] = useState('');
  const term = useDebounced(search.trim());
  const summary = useQuery({ queryKey: ['notifications', 'summary'], queryFn: () => unwrap(api.GET('/api/v1/Notification/Summary')) });
  const list = useInfiniteQuery({
    queryKey: ['notifications', 'list', unreadOnly, category, term],
    initialPageParam: 1,
    queryFn: ({ pageParam }) =>
      unwrap(api.GET('/api/v1/Notification', {
        params: { query: { Page_Number: pageParam, Page_Size: PAGE, ...(unreadOnly ? { Unread_Only: true } : {}), ...(category ? { Category: category } : {}), ...(term ? { Search: term } : {}) } },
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
  const open = (n: Notification) => {
    if (!n.readAt) markRead.mutate(n.id);
    const route = routeOfNotification(n.sourceType);
    if (route) router.push(route);
  };
  const items = list.data?.pages.flatMap((p) => p.items) ?? [];
  const unread = summary.data?.unread ?? 0;
  const byCategory = summary.data?.unreadByCategory ?? {};
  const pending = category ? (byCategory[category] ?? 0) : unread;

  return (
    <Screen refreshing={list.isRefetching} onRefresh={() => { void list.refetch(); void summary.refetch(); }}>
      <Card
        title={unread > 0 ? `${vi.notifications.title} · ${vi.notifications.unreadCount(unread)}` : vi.notifications.title}
        right={
          <Button small icon="checkmark-done" title={category ? vi.notifications.markCategoryRead : vi.notifications.markAllRead} disabled={pending === 0}
            loading={markAll.isPending} onPress={() => markAll.mutate()} testID="notification-mark-all" />
        }
      >
        <Segmented value={unreadOnly ? 'unread' : 'all'} onChange={(v) => setUnreadOnly(v === 'unread')}
          options={[{ value: 'all', label: vi.notifications.all }, { value: 'unread', label: unread > 0 ? `${vi.notifications.unread} (${unread})` : vi.notifications.unread }]} />
        <ScrollView horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={styles.chips}>
          <Chip testID="notification-category-all" label={vi.notifications.all} selected={!category} onPress={() => setCategory(undefined)} />
          {CATEGORIES.map((c) => {
            const count = byCategory[c] ?? 0;
            const label = count > 0 ? `${vi.notifications.categoriesShort[c]} ${count > 99 ? '99+' : count}` : vi.notifications.categoriesShort[c];
            return <Chip key={c} testID={`notification-category-${c}`} label={label} color={metaOf(c).color} selected={category === c} onPress={() => setCategory(c)} />;
          })}
        </ScrollView>
        <SearchBox testID="notification-search" value={search} onChangeText={setSearch} />
      </Card>

      {list.isLoading && <Loading />}
      <ErrorText error={list.error ?? markRead.error ?? markAll.error} />
      {!list.isLoading && items.length === 0 && (
        <Card><Empty icon="notifications-off-outline" text={term ? vi.common.noMatch : unreadOnly ? vi.notifications.noneUnread : vi.notifications.none} /></Card>
      )}
      {items.length > 0 && (
        <View style={styles.list}>
          {items.map((n, i) => <Item key={n.id} n={n} last={i === items.length - 1} onOpen={open} onMarkRead={(x) => markRead.mutate(x.id)} />)}
        </View>
      )}
      {list.hasNextPage && <Button title={vi.notifications.more} icon="chevron-down" onPress={() => void list.fetchNextPage()} loading={list.isFetchingNextPage} />}
    </Screen>
  );
}

function Item({ n, last, onOpen, onMarkRead }: { n: Notification; last: boolean; onOpen: (n: Notification) => void; onMarkRead: (n: Notification) => void }) {
  const isUnread = !n.readAt;
  const { color, icon } = metaOf(n.category);
  const route = routeOfNotification(n.sourceType);
  // Nút ✓ đứng cạnh (không lồng trong) vùng bấm chính: trên web một <button> không được chứa <button> khác.
  return (
    <View style={[styles.item, isUnread && styles.itemUnread, last && { borderBottomWidth: 0 }]}>
      <Pressable testID={`notification-${n.id}`} accessibilityRole="button"
        accessibilityLabel={`${isUnread ? `${vi.notifications.unread}: ` : ''}${n.title}, ${formatDateTime(n.createdAt)}`}
        accessibilityHint={route ? vi.notifications.openHint : isUnread ? vi.notifications.markRead : undefined}
        onPress={() => onOpen(n)}
        style={({ pressed }) => [styles.main, pressed && { opacity: 0.85 }]}>
        <View style={[styles.badge, { backgroundColor: `${color}1a` }]}>
          <Ionicons name={icon} size={17} color={color} />
        </View>
        <View style={{ flex: 1 }}>
          <Text style={[styles.title, isUnread ? styles.titleUnread : styles.titleRead]} numberOfLines={3}>{n.title}</Text>
          <Text style={styles.meta}>
            {labelOf(n.category)} · {formatRelative(n.createdAt)}{isUnread ? '' : ` · ${vi.notifications.read}`}
          </Text>
        </View>
        {!isUnread && route && <Ionicons name="chevron-forward" size={18} color={colors.faint} />}
      </Pressable>
      {isUnread && (
        <View style={styles.side}>
          <View style={styles.dot} />
          <Pressable testID={`notification-read-${n.id}`} accessibilityRole="button" accessibilityLabel={vi.notifications.markRead} hitSlop={8}
            onPress={() => onMarkRead(n)}>
            <Ionicons name="checkmark" size={20} color={colors.muted} />
          </Pressable>
        </View>
      )}
    </View>
  );
}

const styles = StyleSheet.create({
  chips: { gap: 8, paddingVertical: 2 },
  list: { backgroundColor: colors.card, borderRadius: 14, overflow: 'hidden' },
  item: {
    flexDirection: 'row', alignItems: 'flex-start', gap: 12, paddingVertical: 12, paddingHorizontal: 14,
    borderBottomWidth: StyleSheet.hairlineWidth, borderBottomColor: colors.border, borderLeftWidth: 3, borderLeftColor: 'transparent',
  },
  itemUnread: { backgroundColor: colors.primarySoft, borderLeftColor: colors.primary },
  main: { flex: 1, flexDirection: 'row', alignItems: 'flex-start', gap: 12 },
  badge: { width: 36, height: 36, borderRadius: 18, alignItems: 'center', justifyContent: 'center' },
  title: { fontSize: 15, lineHeight: 21 },
  titleUnread: { color: colors.text, fontWeight: '700' },
  titleRead: { color: colors.muted },
  meta: { fontSize: 12, color: colors.muted, marginTop: 3 },
  side: { alignItems: 'center', gap: 10, minWidth: 20 },
  dot: { width: 9, height: 9, borderRadius: 5, backgroundColor: colors.primary, marginTop: 6 },
});
