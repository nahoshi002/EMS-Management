import Constants from 'expo-constants';
import { useEffect, useState } from 'react';
import { KeyboardAvoidingView, Platform, ScrollView, Text, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { useAuth } from '@/auth/AuthContext';
import { sessionStore } from '@/auth/session';
import Ionicons from '@expo/vector-icons/Ionicons';
import { Button, colors, ErrorText, Field, Muted, Notice } from '@/components/ui';
import { tx } from '@/i18n';
import { LanguageSwitch } from '@/components/LanguageSwitch';
import { ThemeSwitch } from '@/components/ThemeSwitch';
import { themedStyles } from '@/lib/theme';

// Bản web: cùng địa chỉ với trang (triển khai sau nginx); bản xem thử Expo (cổng 8081) → API dev cổng 5080 cùng máy.
// Điện thoại/emulator dùng giá trị trong app.json.
function webDefaultServer(): string {
  const { protocol, hostname, port, origin } = window.location;
  return port === '8081' ? `${protocol}//${hostname}:5080` : origin;
}
const defaultServer = Platform.OS === 'web' && typeof window !== 'undefined'
  ? webDefaultServer()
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
          <View style={styles.header}>
            <View style={styles.logo}><Ionicons name="medical" size={34} color={colors.onPrimary} /></View>
            <Text style={styles.brand}>{tx.appName}</Text>
            <Text style={styles.title}>{tx.login.subtitle}</Text>
          </View>
          <LanguageSwitch />
          <ThemeSwitch />
          {sessionExpired && <Notice tone="warning" text={tx.login.expired} />}
          <View style={styles.form}>
            <Text style={styles.formTitle}>{tx.login.title}</Text>
            <Field label={tx.login.server} hint={tx.login.serverHint} value={server} onChangeText={setServer} autoCapitalize="none"
              autoCorrect={false} keyboardType="url" />
            <ErrorText error={error} />
            <Button title={tx.login.submit} icon="log-in-outline" variant="primary" onPress={() => void run('oidc', () => signIn(server.trim()))} disabled={!hasServer}
              loading={busy === 'oidc'} />
            <Muted>{tx.login.hint}</Muted>
          </View>
          {__DEV__ && (
            <View style={[styles.form, styles.dev]}>
              <Text style={styles.devTitle}>{tx.login.devTitle}</Text>
              <Field label={tx.login.companyCode} value={companyCode} onChangeText={setCompanyCode} autoCapitalize="characters" autoCorrect={false} />
              <Field label={tx.login.loginName} value={loginName} onChangeText={setLoginName} autoCapitalize="none" autoCorrect={false} />
              <Button title={tx.login.devSubmit} onPress={() =>
                void run('dev', () => login({ server: server.trim(), companyCode: companyCode.trim(), loginName: loginName.trim() }))}
                disabled={!devValid} loading={busy === 'dev'} />
            </View>
          )}
        </ScrollView>
      </KeyboardAvoidingView>
    </SafeAreaView>
  );
}

const styles = themedStyles(() => ({
  safe: { flex: 1, backgroundColor: colors.navy },
  flex: { flex: 1 },
  wrap: { flexGrow: 1, padding: 20, justifyContent: 'center', gap: 16, width: '100%', maxWidth: 480, alignSelf: 'center' },
  header: { alignItems: 'center', gap: 6, marginBottom: 4 },
  logo: { width: 64, height: 64, borderRadius: 18, backgroundColor: colors.accent, alignItems: 'center', justifyContent: 'center', marginBottom: 6 },
  brand: { fontSize: 28, fontWeight: '800', color: '#fff', textAlign: 'center' },
  title: { fontSize: 14, color: 'rgba(255,255,255,0.75)', textAlign: 'center' },
  form: { gap: 12, backgroundColor: colors.card, borderRadius: 16, padding: 18 },
  formTitle: { fontSize: 18, fontWeight: '700', color: colors.text },
  dev: { backgroundColor: colors.subtle },
  devTitle: { fontSize: 13, fontWeight: '700', color: colors.warning, textTransform: 'uppercase' },
}));
