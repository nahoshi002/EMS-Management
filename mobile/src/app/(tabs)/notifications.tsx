import Ionicons from '@expo/vector-icons/Ionicons';
import { useInfiniteQuery, useMutation, useQuery, useQueryClient, type InfiniteData } from '@tanstack/react-query';
import { router, type Href } from 'expo-router';
import { useCallback, useMemo, useState } from 'react';
import { FlatList, Pressable, RefreshControl, ScrollView, StyleSheet, Text, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { api, unwrap, type Schemas } from '@/api/client';
import { Button, Card, Chip, colors, Empty, ErrorText, Loading, Segmented, type IconName, SearchBox } from '@/components/ui';
import { formatDateTime, formatRelative } from '@/lib/dates';
import { tx } from '@/i18n';
import { useDebounced, usePullRefresh } from '@/lib/listSearch';
import { themedStyles } from '@/lib/theme';

const PAGE = 30;
type Notification = Schemas['MyNotificationDto'];
type NotificationPage = { items: Notification[]; pageNumber: number; pageSize: number; totalCount: number };

/** Nhóm thông báo theo thứ tự cố định (máy chủ: NotificationCategories) – biểu tượng + nhãn chữ + màu nhận diện, giống bản web. */
const CATEGORIES = ['Case', 'Document', 'Personnel', 'Schedule', 'Equipment', 'Other'] as const;
const CATEGORY_META: Record<string, { color: string; icon: IconName }> = {
  Case: { color: '#d4380d', icon: 'headset' },
  Document: { color: '', icon: 'document-text' }, // màu chính của bảng màu hiện hành (metaOf)
  Personnel: { color: '#722ed1', icon: 'people' },
  Schedule: { color: '#08979c', icon: 'calendar' },
  Equipment: { color: '#ad6800', icon: 'construct' },
  Other: { color: '#6b7280', icon: 'notifications' },
};
const metaOf = (c: string) => (c === 'Document' ? { ...CATEGORY_META.Document, color: colors.primary } : CATEGORY_META[c] ?? CATEGORY_META.Other);
const labelOf = (c: string) => tx.notifications.categories[c] ?? tx.notifications.categories.Other;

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
    // Sửa thẳng mục trong các trang đã tải (tối ưu 2026-11-29 – trước đây tải lại mọi trang của mọi bộ lọc); chỉ hỏi lại số chưa đọc.
    onSuccess: (updated, id) => {
      queryClient.setQueriesData<InfiniteData<NotificationPage>>({ queryKey: ['notifications', 'list'] }, (old) => old && {
        ...old,
        pages: old.pages.map((p) => ({ ...p, items: p.items.map((x) => (x.id === id ? { ...x, readAt: updated.readAt ?? new Date().toISOString() } : x)) })),
      });
      void queryClient.invalidateQueries({ queryKey: ['notifications', 'summary'] });
      void queryClient.invalidateQueries({ queryKey: ['dashboard'] });
    },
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
  const items = useMemo(() => list.data?.pages.flatMap((p) => p.items) ?? [], [list.data]);
  const unread = summary.data?.unread ?? 0;
  const byCategory = summary.data?.unreadByCategory ?? {};
  const pending = category ? (byCategory[category] ?? 0) : unread;
  const pull = usePullRefresh(list.refetch, summary.refetch);
  const onMarkRead = useCallback((x: Notification) => markRead.mutate(x.id), [markRead.mutate]);

  // FlatList (cuộn ảo, tối ưu 2026-11-29): chỉ vẽ các mục đang thấy; cuộn gần cuối tự tải trang kế tiếp (vẫn giữ nút "Xem thêm").
  const header = (
    <View style={styles.header}>
      <Card
        title={unread > 0 ? `${tx.notifications.title} · ${tx.notifications.unreadCount(unread)}` : tx.notifications.title}
        right={
          <Button small icon="checkmark-done" title={category ? tx.notifications.markCategoryRead : tx.notifications.markAllRead} disabled={pending === 0}
            loading={markAll.isPending} onPress={() => markAll.mutate()} testID="notification-mark-all" />
        }
      >
        <Segmented value={unreadOnly ? 'unread' : 'all'} onChange={(v) => setUnreadOnly(v === 'unread')}
          options={[{ value: 'all', label: tx.notifications.all }, { value: 'unread', label: unread > 0 ? `${tx.notifications.unread} (${unread})` : tx.notifications.unread }]} />
        <ScrollView horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={styles.chips}>
          <Chip testID="notification-category-all" label={tx.notifications.all} selected={!category} onPress={() => setCategory(undefined)} />
          {CATEGORIES.map((c) => {
            const count = byCategory[c] ?? 0;
            const label = count > 0 ? `${tx.notifications.categoriesShort[c]} ${count > 99 ? '99+' : count}` : tx.notifications.categoriesShort[c];
            return <Chip key={c} testID={`notification-category-${c}`} label={label} color={metaOf(c).color} selected={category === c} onPress={() => setCategory(c)} />;
          })}
        </ScrollView>
        <SearchBox testID="notification-search" value={search} onChangeText={setSearch} />
      </Card>

      {list.isLoading && <Loading />}
      <ErrorText error={list.error ?? markRead.error ?? markAll.error} />
      {!list.isLoading && items.length === 0 && (
        <Card><Empty icon="notifications-off-outline" text={term ? tx.common.noMatch : unreadOnly ? tx.notifications.noneUnread : tx.notifications.none} /></Card>
      )}
    </View>
  );

  return (
    <SafeAreaView style={styles.safe} edges={['left', 'right']}>
      <FlatList
        data={items}
        keyExtractor={(n) => n.id}
        renderItem={({ item, index }) => (
          <Item n={item} first={index === 0} last={index === items.length - 1} onOpen={open} onMarkRead={onMarkRead} />
        )}
        ListHeaderComponent={header}
        ListFooterComponent={list.hasNextPage
          ? <View style={styles.footer}><Button title={tx.notifications.more} icon="chevron-down" onPress={() => void list.fetchNextPage()} loading={list.isFetchingNextPage} /></View>
          : undefined}
        onEndReached={() => { if (list.hasNextPage && !list.isFetchingNextPage) void list.fetchNextPage(); }}
        onEndReachedThreshold={0.5}
        contentContainerStyle={styles.content}
        keyboardShouldPersistTaps="handled"
        refreshControl={<RefreshControl {...pull} colors={[colors.primary]} />}
      />
    </SafeAreaView>
  );
}

function Item({ n, first, last, onOpen, onMarkRead }: {
  n: Notification; first: boolean; last: boolean; onOpen: (n: Notification) => void; onMarkRead: (n: Notification) => void;
}) {
  const isUnread = !n.readAt;
  const { color, icon } = metaOf(n.category);
  const route = routeOfNotification(n.sourceType);
  // Nút ✓ đứng cạnh (không lồng trong) vùng bấm chính: trên web một <button> không được chứa <button> khác.
  return (
    <View style={[styles.item, isUnread && styles.itemUnread, first && styles.itemFirst, last && styles.itemLast]}>
      <Pressable testID={`notification-${n.id}`} accessibilityRole="button"
        accessibilityLabel={`${isUnread ? `${tx.notifications.unread}: ` : ''}${n.title}, ${formatDateTime(n.createdAt)}`}
        accessibilityHint={route ? tx.notifications.openHint : isUnread ? tx.notifications.markRead : undefined}
        onPress={() => onOpen(n)}
        style={({ pressed }) => [styles.main, pressed && { opacity: 0.85 }]}>
        <View style={[styles.badge, { backgroundColor: `${color}1a` }]}>
          <Ionicons name={icon} size={17} color={color} />
        </View>
        <View style={{ flex: 1 }}>
          <Text style={[styles.title, isUnread ? styles.titleUnread : styles.titleRead]} numberOfLines={3}>{n.title}</Text>
          <Text style={styles.meta}>
            {labelOf(n.category)} · {formatRelative(n.createdAt)}{isUnread ? '' : ` · ${tx.notifications.read}`}
          </Text>
        </View>
        {!isUnread && route && <Ionicons name="chevron-forward" size={18} color={colors.faint} />}
      </Pressable>
      {isUnread && (
        <View style={styles.side}>
          <View style={styles.dot} />
          <Pressable testID={`notification-read-${n.id}`} accessibilityRole="button" accessibilityLabel={tx.notifications.markRead} hitSlop={8}
            onPress={() => onMarkRead(n)}>
            <Ionicons name="checkmark" size={20} color={colors.muted} />
          </Pressable>
        </View>
      )}
    </View>
  );
}

const styles = themedStyles(() => ({
  safe: { flex: 1, backgroundColor: colors.background },
  // Cùng khổ với <Screen>: lề 16, tối đa 640 (bản web).
  content: { padding: 16, width: '100%', maxWidth: 640, alignSelf: 'center' },
  header: { gap: 12, marginBottom: 12 },
  footer: { marginTop: 12 },
  chips: { gap: 8, paddingVertical: 2 },
  item: {
    flexDirection: 'row', alignItems: 'flex-start', gap: 12, paddingVertical: 12, paddingHorizontal: 14, backgroundColor: colors.card,
    borderBottomWidth: StyleSheet.hairlineWidth, borderBottomColor: colors.border, borderLeftWidth: 3, borderLeftColor: 'transparent',
  },
  itemFirst: { borderTopLeftRadius: 14, borderTopRightRadius: 14 },
  itemLast: { borderBottomLeftRadius: 14, borderBottomRightRadius: 14, borderBottomWidth: 0 },
  itemUnread: { backgroundColor: colors.primarySoft, borderLeftColor: colors.primary },
  main: { flex: 1, flexDirection: 'row', alignItems: 'flex-start', gap: 12 },
  badge: { width: 36, height: 36, borderRadius: 18, alignItems: 'center', justifyContent: 'center' },
  title: { fontSize: 15, lineHeight: 21 },
  titleUnread: { color: colors.text, fontWeight: '700' },
  titleRead: { color: colors.muted },
  meta: { fontSize: 12, color: colors.muted, marginTop: 3 },
  side: { alignItems: 'center', gap: 10, minWidth: 20 },
  dot: { width: 9, height: 9, borderRadius: 5, backgroundColor: colors.primary, marginTop: 6 },
}));
