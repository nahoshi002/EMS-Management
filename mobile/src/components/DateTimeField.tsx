import DateTimePicker, { DateTimePickerAndroid, type DateTimePickerEvent } from '@react-native-community/datetimepicker';
import Ionicons from '@expo/vector-icons/Ionicons';
import { createElement, useState } from 'react';
import { Platform, Pressable, Text, View } from 'react-native';
import { tx } from '@/i18n';
import { colors } from './ui';
import { themedStyles } from '@/lib/theme';

const pad = (n: number) => String(n).padStart(2, '0');

/** "dd/mm/yyyy" ↔ Date (giờ địa phương của máy – chỉ dùng phần ngày). */
export function vnTextToDate(text: string): Date | null {
  const m = /^(\d{1,2})\/(\d{1,2})\/(\d{4})$/.exec(text.trim());
  if (!m) return null;
  const d = new Date(Number(m[3]), Number(m[2]) - 1, Number(m[1]));
  return d.getDate() === Number(m[1]) && d.getMonth() === Number(m[2]) - 1 ? d : null;
}
export const dateToVnText = (d: Date) => `${pad(d.getDate())}/${pad(d.getMonth() + 1)}/${d.getFullYear()}`;
/** "HH:mm" ↔ Date (ngày bất kỳ, chỉ dùng giờ phút). */
function timeToDate(text: string): Date {
  const m = /^(\d{1,2}):(\d{2})$/.exec(text.trim());
  const d = new Date();
  d.setHours(m ? Number(m[1]) : 8, m ? Number(m[2]) : 0, 0, 0);
  return d;
}
const dateToTime = (d: Date) => `${pad(d.getHours())}:${pad(d.getMinutes())}`;
/** "dd/mm/yyyy" ↔ "yyyy-mm-dd" cho ô chọn ngày của trình duyệt. */
const toIso = (text: string) => { const d = vnTextToDate(text); return d ? `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}` : ''; };
const fromIso = (iso: string) => { const [y, m, d] = iso.split('-'); return y && m && d ? `${d}/${m}/${y}` : ''; };

type Mode = 'date' | 'time';

/**
 * Ô chọn ngày / giờ bằng bộ chọn của máy (thay cho gõ tay): Android mở hộp chọn gốc, iOS hiện lịch dưới ô, bản xem thử trên web dùng ô chọn
 * của trình duyệt. Giá trị vẫn là chuỗi "dd/mm/yyyy" hoặc "HH:mm" như các màn dùng trước đây.
 */
function PickerField({ mode, label, value, onChange, testID }: { mode: Mode; label: string; value: string; onChange: (v: string) => void; testID?: string }) {
  const [iosOpen, setIosOpen] = useState(false);
  const current = mode === 'date' ? (vnTextToDate(value) ?? new Date()) : timeToDate(value);
  const apply = (_: DateTimePickerEvent, picked?: Date) => {
    if (Platform.OS === 'ios') setIosOpen(false);
    if (picked) onChange(mode === 'date' ? dateToVnText(picked) : dateToTime(picked));
  };

  if (Platform.OS === 'web') {
    return (
      <View style={styles.field}>
        <Text style={styles.label}>{label}</Text>
        {createElement('input', {
          type: mode,
          'aria-label': label,
          'data-testid': testID,
          value: mode === 'date' ? toIso(value) : value,
          onChange: (e: { target: { value: string } }) => onChange(mode === 'date' ? fromIso(e.target.value) : e.target.value),
          style: webInput(),
        })}
      </View>
    );
  }

  const open = () => {
    if (Platform.OS === 'android') DateTimePickerAndroid.open({ value: current, mode, is24Hour: true, onChange: apply });
    else setIosOpen((o) => !o);
  };
  return (
    <View style={styles.field}>
      <Text style={styles.label}>{label}</Text>
      <Pressable testID={testID} accessibilityRole="button" accessibilityLabel={label} accessibilityHint={mode === 'date' ? tx.common.pickDate : tx.common.pickTime}
        onPress={open} style={styles.box}>
        <Text style={[styles.value, !value && { color: colors.faint }]}>{value || (mode === 'date' ? tx.common.pickDate : tx.common.pickTime)}</Text>
        <Ionicons name={mode === 'date' ? 'calendar-outline' : 'time-outline'} size={18} color={colors.primary} />
      </Pressable>
      {Platform.OS === 'ios' && iosOpen && (
        <DateTimePicker value={current} mode={mode} display={mode === 'date' ? 'inline' : 'spinner'} locale="vi-VN" is24Hour onChange={apply} />
      )}
    </View>
  );
}

export function DateField(props: { label: string; value: string; onChange: (v: string) => void; testID?: string }) {
  return <PickerField mode="date" {...props} />;
}

export function TimeField(props: { label: string; value: string; onChange: (v: string) => void; testID?: string }) {
  return <PickerField mode="time" {...props} />;
}

const webInput = () => ({ // hàm: đọc bảng màu hiện hành (nền tối 2026-12-06)
  border: `1px solid ${colors.border}`, borderRadius: 10, padding: '10px 12px', fontSize: 15, color: colors.text,
  backgroundColor: colors.input, fontFamily: 'inherit', width: '100%', boxSizing: 'border-box',
});

const styles = themedStyles(() => ({
  field: { gap: 6 },
  label: { fontSize: 14, color: colors.text, fontWeight: '600' },
  box: {
    flexDirection: 'row', alignItems: 'center', justifyContent: 'space-between', borderWidth: 1, borderColor: colors.border, borderRadius: 10,
    paddingHorizontal: 12, paddingVertical: 11, backgroundColor: colors.input,
  },
  value: { fontSize: 15, color: colors.text },
}));
