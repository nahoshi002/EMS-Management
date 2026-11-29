import Ionicons from '@expo/vector-icons/Ionicons';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { router } from 'expo-router';
import { Tabs } from 'expo-router/tabs';
import { useEffect } from 'react';
import { Platform, type ColorValue } from 'react-native';
import { api, unwrap } from '@/api/client';
import { colors, type IconName } from '@/components/ui';
import { headerOptions } from '@/components/headerOptions';
import { vi } from '@/i18n/vi';
import { setBadge, subscribePush } from '@/lib/push';

/** Biểu tượng tab: đặc khi đang chọn, viền khi không. */
const icon = (name: IconName, active: IconName) => ({ color, size, focused }: { color: ColorValue; size: number; focused: boolean }) => (
  <Ionicons name={focused ? active : name} color={color as string} size={size} />
);

/** Năm tab chính; số thông báo chưa đọc hiện trên tab và biểu tượng app (làm mới mỗi phút khi app mở). */
export default function TabsLayout() {
  const summary = useQuery({
    queryKey: ['notifications', 'summary'],
    queryFn: () => unwrap(api.GET('/api/v1/Notification/Summary')),
    refetchInterval: 60_000,
  });
  const count = summary.data?.unread ?? 0;
  useEffect(() => {
    void setBadge(count);
  }, [count]);
  // Push tới khi app đang mở → làm mới thông báo + trang chủ ngay; chạm vào push → mở màn Thông báo.
  const queryClient = useQueryClient();
  useEffect(
    () =>
      subscribePush(
        () => {
          void queryClient.invalidateQueries({ queryKey: ['notifications'] });
          void queryClient.invalidateQueries({ queryKey: ['dashboard'] });
        },
        () => router.navigate('/notifications'),
      ),
    [queryClient],
  );

  return (
    <Tabs
      screenOptions={{
        ...headerOptions,
        tabBarActiveTintColor: colors.primary,
        tabBarInactiveTintColor: colors.muted,
        tabBarLabelStyle: { fontSize: 11.5, lineHeight: 14, fontWeight: '600', flexShrink: 0 },
        // Web (bản xem thử): thanh tab 49 px không đủ cho biểu tượng + nhãn xếp chồng ở khổ điện thoại; app native giữ chiều cao theo vùng an toàn.
        tabBarStyle: Platform.OS === 'web' ? { borderTopColor: colors.border, height: 62, paddingTop: 6, paddingBottom: 8 } : { borderTopColor: colors.border },
      }}
    >
      <Tabs.Screen name="index" options={{ title: vi.tabs.home, tabBarIcon: icon('home-outline', 'home') }} />
      <Tabs.Screen name="time" options={{ title: vi.tabs.time, tabBarIcon: icon('finger-print-outline', 'finger-print') }} />
      <Tabs.Screen name="work" options={{ title: vi.tabs.work, tabBarIcon: icon('checkmark-done-circle-outline', 'checkmark-done-circle') }} />
      <Tabs.Screen
        name="notifications"
        options={{
          title: vi.tabs.notifications,
          tabBarIcon: icon('notifications-outline', 'notifications'),
          tabBarBadge: count > 0 ? (count > 99 ? '99+' : count) : undefined,
          tabBarBadgeStyle: { backgroundColor: colors.danger, fontSize: 10 },
        }}
      />
      <Tabs.Screen name="me" options={{ title: vi.tabs.me, tabBarIcon: icon('person-circle-outline', 'person-circle') }} />
    </Tabs>
  );
}
