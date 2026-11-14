import Constants from 'expo-constants';
import { useEffect, useState } from 'react';
import { KeyboardAvoidingView, Platform, StyleSheet, Text, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { useAuth } from '@/auth/AuthContext';
import { sessionStore } from '@/auth/session';
import { Button, colors, ErrorText, Field, Notice } from '@/components/ui';
import { vi } from '@/i18n/vi';

// Bản web (xem thử) mặc định cùng địa chỉ với trang; điện thoại/emulator dùng giá trị trong app.json.
const defaultServer = Platform.OS === 'web' && typeof window !== 'undefined'
  ? window.location.origin
  : (Constants.expoConfig?.extra?.defaultApiUrl as string | undefined) ?? '';

/** Đăng nhập (Dev-Token như web – KT-01 chưa chốt; lớp xác thực thay được khi có OIDC). */
export default function LoginScreen() {
  const { login, sessionExpired } = useAuth();
  const [server, setServer] = useState(defaultServer);
  const [companyCode, setCompanyCode] = useState('NAH');
  const [loginName, setLoginName] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);

  useEffect(() => {
    void sessionStore.loadPrefs().then((p) => {
      if (!p) return;
      setServer(p.server);
      setCompanyCode(p.companyCode);
      setLoginName(p.loginName);
    });
  }, []);

  const valid = server.trim() !== '' && companyCode.trim() !== '' && loginName.trim() !== '';
  const submit = async () => {
    setBusy(true);
    setError(null);
    try {
      await login({ server: server.trim(), companyCode: companyCode.trim(), loginName: loginName.trim() });
    } catch (e) {
      setError(e);
    } finally {
      setBusy(false);
    }
  };

  return (
    <SafeAreaView style={styles.safe}>
      <KeyboardAvoidingView behavior={Platform.OS === 'ios' ? 'padding' : undefined} style={styles.wrap}>
        <Text style={styles.brand}>{vi.appName}</Text>
        <Text style={styles.title}>{vi.login.title}</Text>
        {sessionExpired && <Notice tone="warning" text={vi.login.expired} />}
        <View style={styles.form}>
          <Field label={vi.login.server} hint={vi.login.serverHint} value={server} onChangeText={setServer} autoCapitalize="none" autoCorrect={false}
            keyboardType="url" />
          <Field label={vi.login.companyCode} value={companyCode} onChangeText={setCompanyCode} autoCapitalize="characters" autoCorrect={false} />
          <Field label={vi.login.loginName} value={loginName} onChangeText={setLoginName} autoCapitalize="none" autoCorrect={false}
            onSubmitEditing={() => valid && void submit()} />
          <ErrorText error={error} />
          <Button title={vi.login.submit} variant="primary" onPress={() => void submit()} disabled={!valid} loading={busy} />
        </View>
      </KeyboardAvoidingView>
    </SafeAreaView>
  );
}

const styles = StyleSheet.create({
  safe: { flex: 1, backgroundColor: colors.background },
  wrap: { flex: 1, padding: 24, justifyContent: 'center', gap: 12 },
  brand: { fontSize: 28, fontWeight: '700', color: colors.primary, textAlign: 'center' },
  title: { fontSize: 16, color: colors.muted, textAlign: 'center', marginBottom: 8 },
  form: { gap: 12 },
});
