import Ionicons from '@expo/vector-icons/Ionicons';
import { useQuery } from '@tanstack/react-query';
import { Tabs } from 'expo-router/tabs';
import { useEffect } from 'react';
import type { ColorValue } from 'react-native';
import { api, unwrap } from '@/api/client';
import { colors } from '@/components/ui';
import { vi } from '@/i18n/vi';
import { setBadge } from '@/lib/push';

type IconName = keyof typeof Ionicons.glyphMap;
const icon = (name: IconName) => ({ color, size }: { color: ColorValue; size: number }) => <Ionicons name={name} color={color as string} size={size} />;

/** Năm tab chính; số thông báo chưa đọc hiện trên tab và biểu tượng app (làm mới mỗi phút khi app mở). */
export default function TabsLayout() {
  const unread = useQuery({
    queryKey: ['notifications', 'unreadCount'],
    queryFn: async () => (await unwrap(api.GET('/api/v1/Notification', { params: { query: { Unread_Only: true, Page_Size: 1 } } }))).totalCount,
    refetchInterval: 60_000,
  });
  const count = unread.data ?? 0;
  useEffect(() => {
    void setBadge(count);
  }, [count]);

  return (
    <Tabs screenOptions={{ tabBarActiveTintColor: colors.primary, headerTitleAlign: 'center' }}>
      <Tabs.Screen name="index" options={{ title: vi.tabs.home, tabBarIcon: icon('home-outline') }} />
      <Tabs.Screen name="time" options={{ title: vi.tabs.time, tabBarIcon: icon('finger-print-outline') }} />
      <Tabs.Screen name="work" options={{ title: vi.tabs.work, tabBarIcon: icon('checkmark-done-outline') }} />
      <Tabs.Screen
        name="notifications"
        options={{ title: vi.tabs.notifications, tabBarIcon: icon('notifications-outline'), tabBarBadge: count > 0 ? (count > 99 ? '99+' : count) : undefined }}
      />
      <Tabs.Screen name="me" options={{ title: vi.tabs.me, tabBarIcon: icon('person-circle-outline') }} />
    </Tabs>
  );
}
