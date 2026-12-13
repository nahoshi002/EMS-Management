import Ionicons from '@expo/vector-icons/Ionicons';
import type { ReactNode } from 'react';
import {
  ActivityIndicator, Platform, Pressable, RefreshControl, ScrollView, StyleSheet, Text, TextInput, View, type StyleProp, type TextInputProps, type ViewStyle,
} from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { errorMessage } from '@/api/problem';
import { tx } from '@/i18n';
import { colors, themedStyles } from '@/lib/theme';

export type IconName = keyof typeof Ionicons.glyphMap;

/** Bảng màu (sáng/tối – nền tối 2026-12-06) nằm ở lib/theme; giữ export ở đây cho các màn đang import từ ui. */
export { colors };

export type Tone = 'default' | 'primary' | 'success' | 'warning' | 'danger';
/** Màu theo sắc thái – tính lúc dùng để theo bảng màu hiện hành. */
export const toneOf = (tone: Tone): { fg: string; bg: string } => {
  switch (tone) {
    case 'primary': return { fg: colors.primary, bg: colors.primarySoft };
    case 'success': return { fg: colors.success, bg: colors.successSoft };
    case 'warning': return { fg: colors.warning, bg: colors.warningSoft };
    case 'danger': return { fg: colors.danger, bg: colors.dangerSoft };
    default: return { fg: colors.muted, bg: colors.neutralSoft };
  }
};

/** Khung màn hình cuộn được, kéo để làm mới; bản web giới hạn bề ngang như điện thoại cho dễ đọc. */
export function Screen({ children, refreshing = false, onRefresh }: { children: ReactNode; refreshing?: boolean; onRefresh?: () => void }) {
  return (
    <SafeAreaView style={styles.safe} edges={['left', 'right']}>
      <ScrollView
        contentContainerStyle={styles.content}
        keyboardShouldPersistTaps="handled"
        refreshControl={onRefresh ? <RefreshControl refreshing={refreshing} onRefresh={onRefresh} colors={[colors.primary]} /> : undefined}
      >
        {children}
      </ScrollView>
    </SafeAreaView>
  );
}

/** Thẻ nội dung: tiêu đề (có biểu tượng), nút/nhãn bên phải. */
export function Card({ title, icon, children, right, style }: {
  title?: string; icon?: IconName; children: ReactNode; right?: ReactNode; style?: StyleProp<ViewStyle>;
}) {
  return (
    <View style={[styles.card, style]}>
      {(title || right) && (
        <View style={styles.cardHeader}>
          <View style={styles.cardTitleWrap}>
            {icon && <Ionicons name={icon} size={18} color={colors.primary} />}
            {title ? <Text style={styles.cardTitle}>{title}</Text> : null}
          </View>
          {right}
        </View>
      )}
      {children}
    </View>
  );
}

/** Tiêu đề nhóm nội dung giữa các thẻ. */
export function Section({ title, right }: { title: string; right?: ReactNode }) {
  return (
    <View style={styles.section}>
      <Text style={styles.sectionTitle}>{title}</Text>
      {right}
    </View>
  );
}

type Variant = 'primary' | 'default' | 'danger' | 'ghost' | 'success';

export function Button({ title, onPress, variant = 'default', disabled, loading, big, icon, small, testID }: {
  title: string;
  onPress: () => void;
  variant?: Variant;
  disabled?: boolean;
  loading?: boolean;
  big?: boolean;
  small?: boolean;
  icon?: IconName;
  testID?: string;
}) {
  const color = variant === 'danger' ? colors.danger : variant === 'success' ? colors.success : colors.primary;
  const filled = variant === 'primary' || variant === 'success';
  const fg = filled ? colors.onPrimary : color;
  const bg = filled ? color : variant === 'ghost' ? 'transparent' : variant === 'danger' ? colors.dangerSoft : colors.card;
  const border = variant === 'ghost' ? 'transparent' : filled ? color : variant === 'danger' ? colors.dangerBorder : colors.border;
  return (
    <Pressable
      accessibilityRole="button"
      accessibilityLabel={title}
      accessibilityState={{ disabled: !!(disabled || loading) }}
      testID={testID}
      onPress={onPress}
      disabled={disabled || loading}
      style={({ pressed }) => [
        styles.button, big && styles.buttonBig, small && styles.buttonSmall,
        { backgroundColor: bg, borderColor: border, opacity: disabled ? 0.45 : pressed ? 0.85 : 1 },
      ]}
    >
      {loading ? <ActivityIndicator color={fg} /> : (
        <View style={styles.buttonInner}>
          {icon && <Ionicons name={icon} size={big ? 22 : small ? 15 : 17} color={fg} />}
          <Text style={[styles.buttonText, big && styles.buttonTextBig, small && styles.buttonTextSmall, { color: fg }]}>{title}</Text>
        </View>
      )}
    </Pressable>
  );
}

/** Hàng nút chia đều bề ngang. */
export function ButtonRow({ children }: { children: ReactNode }) {
  return <View style={styles.buttonRow}>{children}</View>;
}

export function Field({ label, hint, ...input }: TextInputProps & { label: string; hint?: string }) {
  return (
    <View style={styles.field}>
      <Text style={styles.label}>{label}</Text>
      <TextInput accessibilityLabel={label} placeholderTextColor={colors.faint} style={[styles.input, input.multiline && styles.inputMultiline]} {...input} />
      {hint ? <Text style={styles.hint}>{hint}</Text> : null}
    </View>
  );
}

/**
 * Ô tìm chung của mọi danh sách trên app (2026-11-28): biểu tượng kính lúp, nút xóa, tìm không cần dấu.
 * <paramref name="count"/> = số mục khớp / tổng (hiện khi đang tìm).
 */
export function SearchBox({ value, onChangeText, placeholder, count, testID }: {
  value: string; onChangeText: (v: string) => void; placeholder?: string; count?: { shown: number; total: number }; testID?: string;
}) {
  return (
    <View style={{ gap: 4 }}>
      <View style={styles.search}>
        <Ionicons name="search" size={18} color={colors.muted} />
        <TextInput testID={testID} accessibilityLabel={tx.common.search} placeholder={placeholder ?? tx.common.searchPlaceholder} placeholderTextColor={colors.faint}
          value={value} onChangeText={onChangeText} autoCorrect={false} autoCapitalize="none" returnKeyType="search" style={styles.searchInput} />
        {value ? (
          <Pressable accessibilityRole="button" accessibilityLabel={tx.common.clearSearch} onPress={() => onChangeText('')} hitSlop={10}>
            <Ionicons name="close-circle" size={18} color={colors.muted} />
          </Pressable>
        ) : null}
      </View>
      {value.trim() && count ? <Text style={styles.hint}>{tx.common.matches(count.shown, count.total)}</Text> : null}
    </View>
  );
}

/** Nút "Xem thêm" khi danh sách còn mục chưa hiện (phân trang 10 mục). */
export function ShowMore({ remaining, onPress, loading, testID }: { remaining: number; onPress: () => void; loading?: boolean; testID?: string }) {
  if (remaining <= 0) return null;
  return <Button testID={testID} small icon="chevron-down" title={tx.common.showMore(remaining)} onPress={onPress} loading={loading} />;
}

/** Nhãn trạng thái nền nhạt (luôn có chữ, không chỉ dựa vào màu). */
export function Tag({ text, tone = 'default', icon }: { text: string; tone?: Tone; icon?: IconName }) {
  const c = toneOf(tone);
  return (
    <View style={[styles.tag, { backgroundColor: c.bg }]}>
      {icon && <Ionicons name={icon} size={12} color={c.fg} />}
      <Text style={[styles.tagText, { color: c.fg }]}>{text}</Text>
    </View>
  );
}

/** Dòng danh sách: biểu tượng đầu dòng (tùy chọn), tiêu đề, dòng phụ, phần bên phải; có mũi tên khi bấm được. */
export function Row({ title, subtitle, right, onPress, testID, icon, iconTone = 'primary', last }: {
  title: string; subtitle?: string; right?: ReactNode; onPress?: () => void; testID?: string; icon?: IconName; iconTone?: Tone; last?: boolean;
}) {
  const body = (
    <View style={[styles.row, last && { borderBottomWidth: 0 }]}>
      {icon && <IconBubble name={icon} tone={iconTone} />}
      <View style={{ flex: 1 }}>
        <Text style={styles.rowTitle}>{title}</Text>
        {subtitle ? <Text style={styles.rowSubtitle}>{subtitle}</Text> : null}
      </View>
      {right}
      {onPress && <Ionicons name="chevron-forward" size={18} color={colors.faint} />}
    </View>
  );
  return onPress ? <Pressable testID={testID} accessibilityRole="button" onPress={onPress}>{body}</Pressable> : body;
}

/** Biểu tượng tròn nền nhạt. */
export function IconBubble({ name, tone = 'primary', size = 36 }: { name: IconName; tone?: Tone; size?: number }) {
  const c = toneOf(tone);
  return (
    <View style={{ width: size, height: size, borderRadius: size / 2, backgroundColor: c.bg, alignItems: 'center', justifyContent: 'center' }}>
      <Ionicons name={name} size={size * 0.5} color={c.fg} />
    </View>
  );
}

/** Ảnh đại diện bằng chữ cái đầu của tên. */
export function Avatar({ name, size = 56 }: { name: string; size?: number }) {
  const parts = name.trim().split(/\s+/).filter(Boolean);
  const initials = (parts.length > 1 ? `${parts[0][0]}${parts[parts.length - 1][0]}` : (parts[0] ?? '?').slice(0, 2)).toUpperCase();
  return (
    // Màu nhấn đồng #BC6E45 (giao diện 2026-12-06) – nổi trên cả nền thẻ và băng chào navy.
    <View style={{ width: size, height: size, borderRadius: size / 2, backgroundColor: colors.accent, alignItems: 'center', justifyContent: 'center' }}>
      <Text style={{ color: colors.onPrimary, fontWeight: '700', fontSize: size * 0.36 }}>{initials}</Text>
    </View>
  );
}

/** Ô thao tác nhanh: biểu tượng tròn + nhãn. */
export function ActionTile({ title, icon, onPress, tone = 'primary', badge }: { title: string; icon: IconName; onPress: () => void; tone?: Tone; badge?: number }) {
  return (
    <Pressable accessibilityRole="button" accessibilityLabel={title} onPress={onPress}
      style={({ pressed }) => [styles.actionTile, pressed && { opacity: 0.8 }]}>
      <View>
        <IconBubble name={icon} tone={tone} size={48} />
        {badge ? <View style={styles.badge}><Text style={styles.badgeText}>{badge > 99 ? '99+' : badge}</Text></View> : null}
      </View>
      <Text style={styles.actionText} numberOfLines={2}>{title}</Text>
    </Pressable>
  );
}

/** Ô số liệu: số lớn, nhãn, màu theo mức độ (kèm chữ "Cần chú ý"/"Cảnh báo" để không chỉ dựa vào màu). */
export function StatTile({ value, label, tone = 'primary', onPress, testID, note }: {
  value: string; label: string; tone?: Tone; onPress?: () => void; testID?: string; note?: string;
}) {
  const c = toneOf(tone);
  const body = (
    <View style={[styles.stat, { borderLeftColor: c.fg }]} testID={testID}>
      <Text style={[styles.statValue, { color: tone === 'default' ? colors.text : c.fg }]}>{value}</Text>
      <Text style={styles.statLabel} numberOfLines={2}>{label}</Text>
      {note ? <Text style={[styles.statNote, { color: c.fg }]}>{note}</Text> : null}
    </View>
  );
  return onPress ? <Pressable accessibilityRole="button" onPress={onPress} style={({ pressed }) => [{ flex: 1 }, pressed && { opacity: 0.85 }]}>{body}</Pressable>
    : <View style={{ flex: 1 }}>{body}</View>;
}

/** Thanh chọn một trong vài giá trị (Tất cả / Chưa đọc…). */
export function Segmented<T extends string>({ value, options, onChange }: { value: T; options: { value: T; label: string }[]; onChange: (v: T) => void }) {
  return (
    <View style={styles.segmented} accessibilityRole="tablist">
      {options.map((o) => {
        const selected = o.value === value;
        return (
          <Pressable key={o.value} accessibilityRole="tab" accessibilityState={{ selected }} onPress={() => onChange(o.value)}
            style={[styles.segment, selected && styles.segmentSelected]}>
            <Text style={[styles.segmentText, selected && styles.segmentTextSelected]}>{o.label}</Text>
          </Pressable>
        );
      })}
    </View>
  );
}

/** Chip chọn (lọc nhóm, chọn nhanh ngày…). */
export function Chip({ label, selected, onPress, color = colors.primary, testID }: { label: string; selected?: boolean; onPress: () => void; color?: string; testID?: string }) {
  return (
    <Pressable testID={testID} accessibilityRole="button" accessibilityState={{ selected: !!selected }} onPress={onPress}
      style={[styles.chip, { borderColor: selected ? color : colors.border, backgroundColor: selected ? `${color}1a` : colors.card }]}>
      <Text style={[styles.chipText, { color: selected ? color : colors.text }, selected && { fontWeight: '600' }]}>{label}</Text>
    </Pressable>
  );
}

export function Empty({ text, icon = 'file-tray-outline' }: { text: string; icon?: IconName }) {
  return (
    <View style={styles.empty}>
      <Ionicons name={icon} size={28} color={colors.faint} />
      <Text style={styles.emptyText}>{text}</Text>
    </View>
  );
}

export function Loading() {
  return <ActivityIndicator style={{ marginVertical: 16 }} color={colors.primary} />;
}

export function ErrorText({ error }: { error: unknown }) {
  if (!error) return null;
  return <Notice tone="danger" text={errorMessage(error)} />;
}

const noticeIcon: Record<'success' | 'warning' | 'danger' | 'primary', IconName> = {
  success: 'checkmark-circle', warning: 'alert-circle', danger: 'close-circle', primary: 'information-circle',
};

/** Thông điệp kết quả (thành công / cảnh báo / lỗi / thông tin) có biểu tượng. */
export function Notice({ text, tone }: { text: string | null; tone: 'success' | 'warning' | 'danger' | 'primary' }) {
  if (!text) return null;
  const c = toneOf(tone);
  return (
    <View accessibilityLiveRegion="polite" style={[styles.notice, { backgroundColor: c.bg }]}>
      <Ionicons name={noticeIcon[tone]} size={18} color={c.fg} />
      <Text style={[styles.noticeText, { color: c.fg }]}>{text}</Text>
    </View>
  );
}

export function Muted({ children }: { children: ReactNode }) {
  return <Text style={styles.hint}>{children}</Text>;
}

/** Dòng "nhãn — giá trị" trong thẻ thông tin. */
export function InfoLine({ label, value, strong }: { label: string; value: string; strong?: boolean }) {
  return (
    <View style={styles.info}>
      <Text style={styles.infoLabel}>{label}</Text>
      <Text style={[styles.infoValue, strong && { fontWeight: '700', color: colors.text }]}>{value}</Text>
    </View>
  );
}

const shadow = Platform.select({
  web: { boxShadow: '0 1px 3px rgba(15, 39, 68, 0.08)' } as object,
  default: { shadowColor: colors.shadow, shadowOpacity: 0.06, shadowRadius: 6, shadowOffset: { width: 0, height: 2 }, elevation: 1 },
});

const styles = themedStyles(() => ({
  safe: { flex: 1, backgroundColor: colors.background },
  content: { padding: 16, gap: 12, width: '100%', maxWidth: 640, alignSelf: 'center' },
  card: { backgroundColor: colors.card, borderRadius: 14, padding: 16, gap: 10, ...shadow },
  cardHeader: { flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center', gap: 8 },
  cardTitleWrap: { flexDirection: 'row', alignItems: 'center', gap: 8, flexShrink: 1 },
  cardTitle: { fontSize: 16, fontWeight: '700', color: colors.text, flexShrink: 1 },
  section: { flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center', marginTop: 6, paddingHorizontal: 2 },
  sectionTitle: { fontSize: 13, fontWeight: '700', color: colors.muted, textTransform: 'uppercase', letterSpacing: 0.4 },
  button: { borderWidth: 1, borderRadius: 10, paddingVertical: 10, paddingHorizontal: 14, alignItems: 'center', justifyContent: 'center', minHeight: 44 },
  buttonBig: { paddingVertical: 18, borderRadius: 14, minHeight: 60 },
  buttonSmall: { paddingVertical: 6, paddingHorizontal: 10, minHeight: 34, borderRadius: 8 },
  buttonInner: { flexDirection: 'row', alignItems: 'center', gap: 6 },
  buttonText: { fontSize: 15, fontWeight: '600' },
  buttonTextBig: { fontSize: 18 },
  buttonTextSmall: { fontSize: 13 },
  buttonRow: { flexDirection: 'row', gap: 8 },
  field: { gap: 6 },
  label: { fontSize: 14, color: colors.text, fontWeight: '600' },
  input: { borderWidth: 1, borderColor: colors.border, borderRadius: 10, paddingHorizontal: 12, paddingVertical: 11, fontSize: 15, color: colors.text, backgroundColor: colors.input },
  inputMultiline: { minHeight: 76, textAlignVertical: 'top' },
  search: { flexDirection: 'row', alignItems: 'center', gap: 8, borderWidth: 1, borderColor: colors.border, borderRadius: 10, paddingHorizontal: 12, backgroundColor: colors.input },
  searchInput: { flex: 1, paddingVertical: Platform.OS === 'ios' ? 11 : 8, fontSize: 15, color: colors.text },
  hint: { fontSize: 12, color: colors.muted, lineHeight: 17 },
  tag: { flexDirection: 'row', alignItems: 'center', gap: 4, borderRadius: 999, paddingHorizontal: 8, paddingVertical: 3, alignSelf: 'flex-start' },
  tagText: { fontSize: 12, fontWeight: '600' },
  row: { flexDirection: 'row', alignItems: 'center', paddingVertical: 11, gap: 12, borderBottomWidth: StyleSheet.hairlineWidth, borderBottomColor: colors.border },
  rowTitle: { fontSize: 15, color: colors.text, fontWeight: '500' },
  rowSubtitle: { fontSize: 13, color: colors.muted, marginTop: 2, lineHeight: 18 },
  actionTile: { width: '25%', alignItems: 'center', gap: 6, paddingVertical: 6 },
  actionText: { fontSize: 12.5, color: colors.text, textAlign: 'center', fontWeight: '500' },
  badge: { position: 'absolute', top: -4, right: -8, backgroundColor: colors.danger, borderRadius: 9, minWidth: 18, height: 18, paddingHorizontal: 4, alignItems: 'center', justifyContent: 'center' },
  badgeText: { color: colors.onPrimary, fontSize: 11, fontWeight: '700' },
  stat: { backgroundColor: colors.card, borderRadius: 12, padding: 12, borderLeftWidth: 4, minHeight: 86, ...shadow },
  statValue: { fontSize: 26, fontWeight: '800' },
  statLabel: { fontSize: 12.5, color: colors.muted, marginTop: 2 },
  statNote: { fontSize: 11.5, fontWeight: '600', marginTop: 4 },
  segmented: { flexDirection: 'row', backgroundColor: colors.segment, borderRadius: 10, padding: 3 },
  segment: { flex: 1, alignItems: 'center', paddingVertical: 8, borderRadius: 8 },
  segmentSelected: { backgroundColor: colors.card, ...shadow },
  segmentText: { fontSize: 14, color: colors.muted, fontWeight: '500' },
  segmentTextSelected: { color: colors.primary, fontWeight: '700' },
  // Không vượt bề ngang màn hình: nhãn dài (mã · họ tên · đơn vị) xuống dòng trong chip thay vì tràn ra ngoài.
  chip: { borderWidth: 1, borderRadius: 999, paddingHorizontal: 12, paddingVertical: 6, maxWidth: '100%' },
  chipText: { fontSize: 13 },
  empty: { alignItems: 'center', paddingVertical: 18, gap: 6 },
  emptyText: { color: colors.muted, textAlign: 'center', fontSize: 14 },
  notice: { flexDirection: 'row', gap: 8, alignItems: 'flex-start', borderRadius: 10, padding: 12 },
  noticeText: { flex: 1, fontSize: 14, lineHeight: 20, fontWeight: '500' },
  info: { flexDirection: 'row', justifyContent: 'space-between', paddingVertical: 8, gap: 12, borderBottomWidth: StyleSheet.hairlineWidth, borderBottomColor: colors.border },
  infoLabel: { fontSize: 14, color: colors.muted },
  infoValue: { fontSize: 14, color: colors.text, fontWeight: '500', flexShrink: 1, textAlign: 'right' },
}));
