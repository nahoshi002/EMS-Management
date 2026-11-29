import { focusManager, QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { Stack } from 'expo-router';
import { StatusBar } from 'expo-status-bar';
import { useEffect, useState } from 'react';
import { AppState, Platform, type AppStateStatus } from 'react-native';
import { SafeAreaProvider } from 'react-native-safe-area-context';
import { AuthProvider, useAuth } from '@/auth/AuthContext';
import { headerOptions } from '@/components/headerOptions';
import { Loading } from '@/components/ui';
import { vi } from '@/i18n/vi';

export function createQueryClient(): QueryClient {
  return new QueryClient({ defaultOptions: { queries: { retry: 1, staleTime: 30_000 }, mutations: { retry: 0 } } });
}

/** Chưa đăng nhập: chỉ màn hình đăng nhập; đã đăng nhập: các tab và màn hình chức năng (Stack.Protected). */
function RootNavigator() {
  const { status } = useAuth();
  if (status === 'loading') return <Loading />;
  const signedIn = status === 'signedIn';
  return (
    <Stack screenOptions={{ ...headerOptions, headerBackTitle: vi.common.close }}>
      <Stack.Protected guard={signedIn}>
        <Stack.Screen name="(tabs)" options={{ headerShown: false }} />
        <Stack.Screen name="equipment" options={{ title: vi.equipment.title }} />
        <Stack.Screen name="leave" options={{ title: vi.leave.title }} />
        <Stack.Screen name="payslips" options={{ title: vi.me.payslips }} />
        <Stack.Screen name="swaps" options={{ title: vi.swaps.title }} />
        <Stack.Screen name="profile" options={{ title: vi.me.profile }} />
      </Stack.Protected>
      <Stack.Protected guard={!signedIn}>
        <Stack.Screen name="login" options={{ headerShown: false }} />
      </Stack.Protected>
    </Stack>
  );
}

/**
 * App quay lại nền trước → TanStack Query coi như "trang được focus": tải lại dữ liệu đã cũ; khi chạy nền thì dừng hỏi định kỳ
 * (refetchInterval) – tối ưu 2026-11-29. Bản web xem thử đã có sự kiện focus của trình duyệt.
 */
function useAppStateFocus() {
  useEffect(() => {
    if (Platform.OS === 'web') return;
    const sub = AppState.addEventListener('change', (state: AppStateStatus) => focusManager.setFocused(state === 'active'));
    return () => sub.remove();
  }, []);
}

export default function RootLayout() {
  const [client] = useState(createQueryClient);
  useAppStateFocus();
  return (
    <SafeAreaProvider>
      <QueryClientProvider client={client}>
        <AuthProvider>
          <StatusBar style="light" />
          <RootNavigator />
        </AuthProvider>
      </QueryClientProvider>
    </SafeAreaProvider>
  );
}
