import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Text, View } from 'react-native';
import { api, unwrap, type Schemas } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { Button, ButtonRow, Card, colors, Empty, ErrorText, Field, Loading, Notice, Screen, Tag } from '@/components/ui';
import { locale, tx } from '@/i18n';
import { addDays, formatDate, todayVn, weekday } from '@/lib/dates';
import { themedStyles } from '@/lib/theme';

type Day = Schemas['AttendanceListItemDto'];

/** Tháng [ngày đầu, ngày cuối] (máy chủ lọc Work_Date bao gồm cả hai đầu). */
export function monthRange(month: string): { from: string; to: string } {
  const from = `${month}-01`;
  const [y, m] = month.split('-').map(Number);
  const next = m === 12 ? `${y + 1}-01-01` : `${y}-${String(m + 1).padStart(2, '0')}-01`;
  return { from, to: addDays(next, -1) };
}

export function shiftMonth(month: string, delta: number): string {
  const [y, m] = month.split('-').map(Number);
  const index = y * 12 + (m - 1) + delta;
  return `${Math.floor(index / 12)}-${String((index % 12) + 1).padStart(2, '0')}`;
}

const hours = (minutes: number) => (minutes / 60).toLocaleString(locale(), { maximumFractionDigits: 2 });

/** "7,5" / "7.5" / "8" → phút (0–24 giờ); sai → null. */
export function hoursToMinutes(text: string): number | null {
  const value = Number(text.trim().replace(',', '.'));
  if (!Number.isFinite(value) || value < 0 || value > 24 || text.trim() === '') return null;
  return Math.round(value * 60);
}

/**
 * Công của tôi theo tháng (API-TIME-01) và giải trình công (FR-TIME-005/006, bước 4 – 2026-12-06): gửi giải trình kèm số giờ đề nghị rồi trình duyệt;
 * công chỉ đổi khi giải trình được duyệt. Kỳ đã khóa thì máy chủ từ chối.
 */
export default function AttendanceScreen() {
  const { me, can } = useAuth();
  const queryClient = useQueryClient();
  const employeeId = me?.employeeId ?? '';
  const [month, setMonth] = useState(todayVn().slice(0, 7));
  const [editing, setEditing] = useState<string | null>(null);
  const [reason, setReason] = useState('');
  const [value, setValue] = useState('');
  const [problem, setProblem] = useState<string | null>(null);
  const [message, setMessage] = useState<string | null>(null);
  const range = monthRange(month);
  const list = useQuery({
    queryKey: ['myAttendance', employeeId, month],
    queryFn: () => unwrap(api.GET('/api/v1/Attendance', { params: { query: { Employee_ID: employeeId, From: range.from, To: range.to, Page_Size: 62, Sort_By: 'workDate' } } })),
    enabled: !!employeeId && can(P.attendance.read),
  });
  const adjust = useMutation({
    mutationFn: async ({ day, minutes }: { day: Day; minutes: number }) => {
      const created = await unwrap(api.POST('/api/v1/Attendance/{id}/Adjustments', {
        params: { path: { id: day.id } }, body: { reason: reason.trim(), workedMinutes: minutes, approvedOvertimeMinutes: null, status: null },
      }));
      if (can(P.attendanceAdjustment.submit))
        await unwrap(api.POST('/api/v1/Attendance_Adjustment/{id}/Submit', { params: { path: { id: created.id } } }));
    },
    onSuccess: async () => {
      setEditing(null);
      setMessage(tx.attendance.sent);
      await queryClient.invalidateQueries({ queryKey: ['myAttendance'] });
    },
  });
  const send = (day: Day) => {
    setProblem(null);
    const minutes = hoursToMinutes(value);
    if (minutes === null) return setProblem(tx.attendance.invalidHours);
    if (!reason.trim()) return setProblem(tx.requests.reasonRequired);
    adjust.mutate({ day, minutes });
  };

  const days = list.data?.items ?? [];
  const worked = days.reduce((s, d) => s + d.workedMinutes, 0);
  const t = tx.attendance;
  return (
    <Screen onRefresh={() => void list.refetch()} refreshing={list.isRefetching}>
      <ButtonRow>
        <View style={{ flex: 1 }}><Button small icon="chevron-back" title={t.prev} onPress={() => setMonth(shiftMonth(month, -1))} /></View>
        <Text style={styles.month}>{`${t.month} ${month.slice(5)}/${month.slice(0, 4)}`}</Text>
        <View style={{ flex: 1 }}><Button small icon="chevron-forward" title={t.next} onPress={() => setMonth(shiftMonth(month, 1))} /></View>
      </ButtonRow>
      <Notice tone="success" text={message} />
      {list.isLoading && <Loading />}
      <ErrorText error={list.error} />
      {days.length > 0 && <Text style={styles.total}>{t.total(days.filter((d) => d.workedMinutes > 0).length, hours(worked))}</Text>}
      {!list.isLoading && days.length === 0 && <Card><Empty text={t.none} icon="calendar-outline" /></Card>}
      {days.map((d) => (
        <Card key={d.id}>
          <View style={styles.row}>
            <View style={styles.date}>
              <Text style={styles.weekday}>{weekday(d.workDate)}</Text>
              <Text style={styles.day}>{formatDate(d.workDate).slice(0, 5)}</Text>
            </View>
            <View style={{ flex: 1, gap: 2 }}>
              <Text style={styles.hours}>{t.worked(hours(d.workedMinutes))}</Text>
              {d.approvedOvertimeMinutes > 0 && <Text style={styles.sub}>{t.overtime(hours(d.approvedOvertimeMinutes))}</Text>}
            </View>
            <Tag text={d.pendingApproval ? t.pending : (t.statuses[d.status] ?? d.status)} tone={d.pendingApproval ? 'warning' : 'default'} />
          </View>
          {can(P.attendanceAdjustment.create) && editing !== d.id && (
            <Button small icon="create-outline" title={t.adjust} onPress={() => { setEditing(d.id); setReason(''); setValue(String(d.workedMinutes / 60)); setProblem(null); }} />
          )}
          {editing === d.id && (
            <View style={{ gap: 8 }}>
              <Text style={styles.sub}>{t.adjustTitle(formatDate(d.workDate))}</Text>
              <Field label={t.hours} value={value} onChangeText={setValue} keyboardType="decimal-pad" />
              <Field label={t.reason} value={reason} onChangeText={setReason} multiline />
              <Notice tone="danger" text={problem} />
              <ErrorText error={adjust.error} />
              <ButtonRow>
                <View style={{ flex: 1 }}><Button title={tx.common.cancel} onPress={() => setEditing(null)} /></View>
                <View style={{ flex: 1 }}><Button title={t.send} icon="send" variant="primary" onPress={() => send(d)} loading={adjust.isPending} /></View>
              </ButtonRow>
            </View>
          )}
        </Card>
      ))}
    </Screen>
  );
}

const styles = themedStyles(() => ({
  month: { alignSelf: 'center', fontSize: 15, fontWeight: '700', color: colors.text, paddingHorizontal: 4 },
  total: { fontSize: 14, color: colors.muted, textAlign: 'center' },
  row: { flexDirection: 'row', alignItems: 'center', gap: 12 },
  date: { width: 48, height: 48, borderRadius: 10, backgroundColor: colors.neutralSoft, alignItems: 'center', justifyContent: 'center' },
  weekday: { fontSize: 11, color: colors.muted },
  day: { fontSize: 14, fontWeight: '700', color: colors.text },
  hours: { fontSize: 15.5, fontWeight: '600', color: colors.text },
  sub: { fontSize: 13, color: colors.muted },
}));
