import { focusManager, QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { DarkTheme, DefaultTheme, Stack, ThemeProvider } from 'expo-router';
import { StatusBar } from 'expo-status-bar';
import React, { useEffect, useState } from 'react';
import { AppState, Platform, type AppStateStatus } from 'react-native';
import { SafeAreaProvider } from 'react-native-safe-area-context';
import { AuthProvider, useAuth } from '@/auth/AuthContext';
import { headerOptions } from '@/components/headerOptions';
import { Loading } from '@/components/ui';
import { loadLanguage, tx, useLanguage } from '@/i18n';
import { colors, loadThemeMode, useThemeMode } from '@/lib/theme';

export function createQueryClient(): QueryClient {
  return new QueryClient({ defaultOptions: { queries: { retry: 1, staleTime: 30_000 }, mutations: { retry: 0 } } });
}

/** Chưa đăng nhập: chỉ màn hình đăng nhập; đã đăng nhập: các tab và màn hình chức năng (Stack.Protected). */
function RootNavigator() {
  const { status } = useAuth();
  if (status === 'loading') return <Loading />;
  const signedIn = status === 'signedIn';
  return (
    <Stack screenOptions={{ ...headerOptions(), headerBackTitle: tx.common.close }}>
      <Stack.Protected guard={signedIn}>
        <Stack.Screen name="(tabs)" options={{ headerShown: false }} />
        <Stack.Screen name="equipment" options={{ title: tx.equipment.title }} />
        <Stack.Screen name="leave" options={{ title: tx.leave.title }} />
        <Stack.Screen name="payslips" options={{ title: tx.me.payslips }} />
        <Stack.Screen name="swaps" options={{ title: tx.swaps.title }} />
        <Stack.Screen name="profile" options={{ title: tx.me.profile }} />
        <Stack.Screen name="face" options={{ title: tx.face.title }} />
        <Stack.Screen name="attachments" options={{ title: tx.attachments.title }} />
        <Stack.Screen name="assistant" options={{ title: tx.assistant.title }} />
        <Stack.Screen name="approval" options={{ title: tx.approval.title }} />
        <Stack.Screen name="requests" options={{ title: tx.requests.title }} />
        <Stack.Screen name="attendance" options={{ title: tx.attendance.title }} />
        <Stack.Screen name="timesheets" options={{ title: tx.timesheet.title }} />
        <Stack.Screen name="incidents" options={{ title: tx.incident.title }} />
        <Stack.Screen name="maintenance" options={{ title: tx.maintenance.title }} />
        <Stack.Screen name="roster" options={{ title: tx.roster.title }} />
        <Stack.Screen name="delegations" options={{ title: tx.delegation.title }} />
        <Stack.Screen name="signing" options={{ title: tx.signing.title }} />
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

/** Đa ngôn ngữ (ADR-0013): đọc ngôn ngữ đã nhớ trước khi vẽ; đổi ngôn ngữ → dựng lại cây giao diện (key). */
function LanguageGate({ children }: { children: React.ReactNode }) {
  const [ready, setReady] = useState(false);
  const language = useLanguage();
  useEffect(() => {
    void loadLanguage().finally(() => setReady(true));
  }, []);
  if (!ready) return <Loading />;
  return <React.Fragment key={language}>{children}</React.Fragment>;
}

/**
 * Nền tối (2026-12-06): đọc chế độ đã nhớ trước khi vẽ; đổi Sáng/Tối (hoặc máy đổi khi chọn Theo máy) → dựng lại cây giao diện để style tính lại
 * theo bảng màu mới; thanh trạng thái và theme điều hướng (nền màn, thanh tab) theo cùng bảng màu.
 */
function ThemeGate({ children }: { children: React.ReactNode }) {
  const [ready, setReady] = useState(false);
  const { dark } = useThemeMode();
  useEffect(() => {
    void loadThemeMode().finally(() => setReady(true));
  }, []);
  if (!ready) return null;
  const base = dark ? DarkTheme : DefaultTheme;
  const navigation = { ...base, colors: { ...base.colors, primary: colors.primary, background: colors.background, card: colors.card, text: colors.text, border: colors.border } };
  return (
    <ThemeProvider value={navigation}>
      <StatusBar style="light" />
      <React.Fragment key={dark ? 'dark' : 'light'}>{children}</React.Fragment>
    </ThemeProvider>
  );
}

export default function RootLayout() {
  const [client] = useState(createQueryClient);
  useAppStateFocus();
  return (
    <SafeAreaProvider>
      <QueryClientProvider client={client}>
        <AuthProvider>
          <ThemeGate>
            <LanguageGate>
              <RootNavigator />
            </LanguageGate>
          </ThemeGate>
        </AuthProvider>
      </QueryClientProvider>
    </SafeAreaProvider>
  );
}
