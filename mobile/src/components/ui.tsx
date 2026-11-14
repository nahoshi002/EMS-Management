import type { ReactNode } from 'react';
import { ActivityIndicator, Pressable, RefreshControl, ScrollView, StyleSheet, Text, TextInput, View, type TextInputProps } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { errorMessage } from '@/api/problem';
import { vi } from '@/i18n/vi';

export const colors = {
  primary: '#1677ff',
  danger: '#cf1322',
  warning: '#d48806',
  success: '#389e0d',
  text: '#1f1f1f',
  muted: '#8c8c8c',
  border: '#e5e5e5',
  background: '#f5f6f8',
  card: '#ffffff',
};

/** Khung màn hình cuộn được, kéo để làm mới. */
export function Screen({ children, refreshing = false, onRefresh }: { children: ReactNode; refreshing?: boolean; onRefresh?: () => void }) {
  return (
    <SafeAreaView style={styles.safe} edges={['left', 'right']}>
      <ScrollView
        contentContainerStyle={styles.content}
        keyboardShouldPersistTaps="handled"
        refreshControl={onRefresh ? <RefreshControl refreshing={refreshing} onRefresh={onRefresh} /> : undefined}
      >
        {children}
      </ScrollView>
    </SafeAreaView>
  );
}

export function Card({ title, children, right }: { title?: string; children: ReactNode; right?: ReactNode }) {
  return (
    <View style={styles.card}>
      {(title || right) && (
        <View style={styles.cardHeader}>
          {title ? <Text style={styles.cardTitle}>{title}</Text> : <View />}
          {right}
        </View>
      )}
      {children}
    </View>
  );
}

type Variant = 'primary' | 'default' | 'danger';

export function Button({ title, onPress, variant = 'default', disabled, loading, big, testID }: {
  title: string;
  onPress: () => void;
  variant?: Variant;
  disabled?: boolean;
  loading?: boolean;
  big?: boolean;
  testID?: string;
}) {
  const filled = variant !== 'default';
  const color = variant === 'danger' ? colors.danger : colors.primary;
  return (
    <Pressable
      accessibilityRole="button"
      accessibilityState={{ disabled: !!(disabled || loading) }}
      testID={testID}
      onPress={onPress}
      disabled={disabled || loading}
      style={({ pressed }) => [
        styles.button,
        big && styles.buttonBig,
        { backgroundColor: filled ? color : colors.card, borderColor: color, opacity: disabled ? 0.5 : pressed ? 0.8 : 1 },
      ]}
    >
      {loading ? <ActivityIndicator color={filled ? '#fff' : color} /> : (
        <Text style={[styles.buttonText, big && styles.buttonTextBig, { color: filled ? '#fff' : color }]}>{title}</Text>
      )}
    </Pressable>
  );
}

export function Field({ label, hint, ...input }: TextInputProps & { label: string; hint?: string }) {
  return (
    <View style={styles.field}>
      <Text style={styles.label}>{label}</Text>
      <TextInput accessibilityLabel={label} placeholderTextColor={colors.muted} style={styles.input} {...input} />
      {hint ? <Text style={styles.hint}>{hint}</Text> : null}
    </View>
  );
}

export function Tag({ text, tone = 'default' }: { text: string; tone?: 'default' | 'success' | 'warning' | 'danger' }) {
  const color = tone === 'success' ? colors.success : tone === 'warning' ? colors.warning : tone === 'danger' ? colors.danger : colors.muted;
  return <Text style={[styles.tag, { color, borderColor: color }]}>{text}</Text>;
}

export function Row({ title, subtitle, right, onPress, testID }: { title: string; subtitle?: string; right?: ReactNode; onPress?: () => void; testID?: string }) {
  const body = (
    <View style={styles.row}>
      <View style={{ flex: 1 }}>
        <Text style={styles.rowTitle}>{title}</Text>
        {subtitle ? <Text style={styles.rowSubtitle}>{subtitle}</Text> : null}
      </View>
      {right}
    </View>
  );
  return onPress ? <Pressable testID={testID} onPress={onPress}>{body}</Pressable> : body;
}

export function Empty({ text }: { text: string }) {
  return <Text style={styles.empty}>{text}</Text>;
}

export function Loading() {
  return <ActivityIndicator style={{ marginVertical: 16 }} color={colors.primary} />;
}

export function ErrorText({ error }: { error: unknown }) {
  if (!error) return null;
  return <Text style={styles.error}>{errorMessage(error)}</Text>;
}

/** Thông điệp kết quả (thành công / cảnh báo / lỗi) dưới nút thao tác. */
export function Notice({ text, tone }: { text: string | null; tone: 'success' | 'warning' | 'danger' }) {
  if (!text) return null;
  const color = tone === 'success' ? colors.success : tone === 'warning' ? colors.warning : colors.danger;
  return <Text accessibilityLiveRegion="polite" style={[styles.notice, { color, borderColor: color }]}>{text}</Text>;
}

export function Muted({ children }: { children: ReactNode }) {
  return <Text style={styles.hint}>{children}</Text>;
}

export const loadingText = vi.common.loading;

const styles = StyleSheet.create({
  safe: { flex: 1, backgroundColor: colors.background },
  content: { padding: 16, gap: 12 },
  card: { backgroundColor: colors.card, borderRadius: 10, padding: 14, gap: 8, borderWidth: StyleSheet.hairlineWidth, borderColor: colors.border },
  cardHeader: { flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center' },
  cardTitle: { fontSize: 16, fontWeight: '600', color: colors.text },
  button: { borderWidth: 1, borderRadius: 8, paddingVertical: 10, paddingHorizontal: 14, alignItems: 'center', justifyContent: 'center', minHeight: 44 },
  buttonBig: { paddingVertical: 18, borderRadius: 12 },
  buttonText: { fontSize: 15, fontWeight: '600' },
  buttonTextBig: { fontSize: 18 },
  field: { gap: 4 },
  label: { fontSize: 14, color: colors.text, fontWeight: '500' },
  input: { borderWidth: 1, borderColor: colors.border, borderRadius: 8, paddingHorizontal: 12, paddingVertical: 10, fontSize: 15, color: colors.text, backgroundColor: '#fff' },
  hint: { fontSize: 12, color: colors.muted },
  tag: { fontSize: 12, borderWidth: 1, borderRadius: 4, paddingHorizontal: 6, paddingVertical: 1, overflow: 'hidden' },
  row: { flexDirection: 'row', alignItems: 'center', paddingVertical: 10, gap: 8, borderBottomWidth: StyleSheet.hairlineWidth, borderBottomColor: colors.border },
  rowTitle: { fontSize: 15, color: colors.text },
  rowSubtitle: { fontSize: 13, color: colors.muted, marginTop: 2 },
  empty: { color: colors.muted, textAlign: 'center', paddingVertical: 12 },
  error: { color: colors.danger },
  notice: { borderWidth: 1, borderRadius: 8, padding: 10 },
});
