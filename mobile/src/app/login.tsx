import Constants from 'expo-constants';
import { useEffect, useState } from 'react';
import { KeyboardAvoidingView, Platform, ScrollView, StyleSheet, Text, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { useAuth } from '@/auth/AuthContext';
import { sessionStore } from '@/auth/session';
import { Button, colors, ErrorText, Field, Muted, Notice } from '@/components/ui';
import { vi } from '@/i18n/vi';

// Bản web (xem thử) mặc định cùng địa chỉ với trang; điện thoại/emulator dùng giá trị trong app.json.
const defaultServer = Platform.OS === 'web' && typeof window !== 'undefined'
  ? window.location.origin
  : (Constants.expoConfig?.extra?.defaultApiUrl as string | undefined) ?? '';

/**
 * KT-01: nhập địa chỉ máy chủ rồi bấm Đăng nhập → trang đăng nhập EMS mở trong trình duyệt hệ thống (mật khẩu không đi qua app).
 * Bản phát triển (__DEV__) giữ thêm đăng nhập nhanh Dev-Token để thử nhanh trên LocalDB.
 */
export default function LoginScreen() {
  const { signIn, login, sessionExpired } = useAuth();
  const [server, setServer] = useState(defaultServer);
  const [companyCode, setCompanyCode] = useState('NAH');
  const [loginName, setLoginName] = useState('');
  const [busy, setBusy] = useState<'oidc' | 'dev' | null>(null);
  const [error, setError] = useState<unknown>(null);

  useEffect(() => {
    void sessionStore.loadPrefs().then((p) => {
      if (!p) return;
      setServer(p.server);
      if (p.companyCode) setCompanyCode(p.companyCode);
      setLoginName(p.loginName);
    });
  }, []);

  const run = async (kind: 'oidc' | 'dev', action: () => Promise<unknown>) => {
    setBusy(kind);
    setError(null);
    try {
      await action();
    } catch (e) {
      setError(e);
    } finally {
      setBusy(null);
    }
  };

  const hasServer = server.trim() !== '';
  const devValid = hasServer && companyCode.trim() !== '' && loginName.trim() !== '';

  return (
    <SafeAreaView style={styles.safe}>
      <KeyboardAvoidingView behavior={Platform.OS === 'ios' ? 'padding' : undefined} style={styles.flex}>
        <ScrollView contentContainerStyle={styles.wrap} keyboardShouldPersistTaps="handled">
          <Text style={styles.brand}>{vi.appName}</Text>
          <Text style={styles.title}>{vi.login.title}</Text>
          {sessionExpired && <Notice tone="warning" text={vi.login.expired} />}
          <View style={styles.form}>
            <Field label={vi.login.server} hint={vi.login.serverHint} value={server} onChangeText={setServer} autoCapitalize="none"
              autoCorrect={false} keyboardType="url" />
            <ErrorText error={error} />
            <Button title={vi.login.submit} variant="primary" onPress={() => void run('oidc', () => signIn(server.trim()))} disabled={!hasServer}
              loading={busy === 'oidc'} />
            <Muted>{vi.login.hint}</Muted>
          </View>
          {__DEV__ && (
            <View style={[styles.form, styles.dev]}>
              <Text style={styles.devTitle}>{vi.login.devTitle}</Text>
              <Field label={vi.login.companyCode} value={companyCode} onChangeText={setCompanyCode} autoCapitalize="characters" autoCorrect={false} />
              <Field label={vi.login.loginName} value={loginName} onChangeText={setLoginName} autoCapitalize="none" autoCorrect={false} />
              <Button title={vi.login.devSubmit} onPress={() =>
                void run('dev', () => login({ server: server.trim(), companyCode: companyCode.trim(), loginName: loginName.trim() }))}
                disabled={!devValid} loading={busy === 'dev'} />
            </View>
          )}
        </ScrollView>
      </KeyboardAvoidingView>
    </SafeAreaView>
  );
}

const styles = StyleSheet.create({
  safe: { flex: 1, backgroundColor: colors.background },
  flex: { flex: 1 },
  wrap: { flexGrow: 1, padding: 24, justifyContent: 'center', gap: 12 },
  brand: { fontSize: 28, fontWeight: '700', color: colors.primary, textAlign: 'center' },
  title: { fontSize: 16, color: colors.muted, textAlign: 'center', marginBottom: 8 },
  form: { gap: 12 },
  dev: { marginTop: 24, paddingTop: 16, borderTopWidth: StyleSheet.hairlineWidth, borderTopColor: colors.muted },
  devTitle: { fontSize: 13, fontWeight: '600', color: colors.muted },
});
