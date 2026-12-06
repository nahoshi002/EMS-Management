import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Text, View } from 'react-native';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { Button, ButtonRow, Card, colors, Empty, ErrorText, Field, Loading, Notice, Screen, Segmented, Tag } from '@/components/ui';
import { locale, tx } from '@/i18n';
import { addDays, formatDate, todayVn, weekday } from '@/lib/dates';
import { themedStyles } from '@/lib/theme';

type Row = Schemas['TimesheetDto'];
type Tab = 'mine' | 'toApprove';

const hours = (minutes: number) => (minutes / 60).toLocaleString(locale(), { maximumFractionDigits: 2 });

/**
 * Giờ làm dự án (FR-PRJ-004, bước 4 – 2026-12-06): dòng của tôi 60 ngày gần đây (gửi duyệt dòng nháp) và dòng chờ tôi duyệt (người phụ trách công việc /
 * chủ dự án – máy chủ quyết ai được duyệt): Duyệt hoặc Trả lại kèm lý do. Ghi giờ mới làm trên web (chọn dự án/công việc).
 */
export default function TimesheetsScreen() {
  const { me, can } = useAuth();
  const queryClient = useQueryClient();
  const employeeId = me?.employeeId ?? '';
  const [tab, setTab] = useState<Tab>('mine');
  const [returning, setReturning] = useState<string | null>(null);
  const [reason, setReason] = useState('');
  const [problem, setProblem] = useState<string | null>(null);
  const [message, setMessage] = useState<string | null>(null);
  const from = addDays(todayVn(), -60);
  const mine = useQuery({
    queryKey: ['timesheets', 'mine', employeeId],
    queryFn: () => unwrap(api.GET('/api/v1/Timesheet', { params: { query: { Employee_ID: employeeId, From: from } } })),
    enabled: !!employeeId && can(P.timesheet.read),
  });
  const pending = useQuery({
    queryKey: ['timesheets', 'toApprove'],
    queryFn: () => unwrap(api.GET('/api/v1/Timesheet', { params: { query: { Status: 'Submitted' } } })),
    enabled: can(P.timesheet.approve),
  });
  const act = useMutation({
    mutationFn: ({ row, action }: { row: Row; action: 'Submit' | 'Approve' | 'Return' }) => {
      const params = { path: { id: row.id } };
      const headers = ifMatch(row.rowVersion);
      if (action === 'Submit') return unwrap(api.POST('/api/v1/Timesheet/{id}/Submit', { params, headers }));
      if (action === 'Approve') return unwrap(api.POST('/api/v1/Timesheet/{id}/Approve', { params, headers }));
      return unwrap(api.POST('/api/v1/Timesheet/{id}/Return', { params, headers, body: { reason: reason.trim() } }));
    },
    onSuccess: async () => {
      setReturning(null);
      setReason('');
      setMessage(tx.timesheet.done);
      await queryClient.invalidateQueries({ queryKey: ['timesheets'] });
    },
  });

  const t = tx.timesheet;
  const tabs: Tab[] = can(P.timesheet.approve) ? ['mine', 'toApprove'] : ['mine'];
  const rows = (tab === 'mine' ? mine.data : pending.data?.filter((r) => r.employeeId !== employeeId)) ?? [];
  const query = tab === 'mine' ? mine : pending;
  const sorted = [...rows].sort((a, b) => b.workDate.localeCompare(a.workDate));
  return (
    <Screen onRefresh={() => void query.refetch()} refreshing={query.isRefetching}>
      {tabs.length > 1 && <Segmented value={tab} onChange={(v) => { setTab(v); setMessage(null); }} options={tabs.map((v) => ({ value: v, label: t[v] }))} />}
      <Notice tone="success" text={message} />
      {query.isLoading && <Loading />}
      <ErrorText error={query.error ?? act.error} />
      {!query.isLoading && sorted.length === 0 && <Card><Empty text={t.none} icon="timer-outline" /></Card>}
      {sorted.map((r) => (
        <Card key={r.id}>
          <View style={styles.row}>
            <View style={{ flex: 1 }}>
              <Text style={styles.title}>{`${weekday(r.workDate)} ${formatDate(r.workDate)} · ${t.minutes(hours(r.minutes))}`}</Text>
            </View>
            <Tag text={t.statuses[r.status] ?? r.status} tone={r.status === 'Approved' ? 'success' : r.status === 'Returned' ? 'danger' : r.status === 'Submitted' ? 'warning' : 'default'} />
          </View>
          {tab === 'mine' && (r.status === 'Draft' || r.status === 'Returned') && can(P.timesheet.record) && (
            <Button small icon="send" title={t.submit} variant="primary" onPress={() => act.mutate({ row: r, action: 'Submit' })} loading={act.isPending && act.variables?.row === r} />
          )}
          {tab === 'toApprove' && returning !== r.id && (
            <ButtonRow>
              <View style={{ flex: 1 }}><Button small icon="checkmark" title={t.approve} variant="success" onPress={() => act.mutate({ row: r, action: 'Approve' })} loading={act.isPending && act.variables?.row === r} /></View>
              <View style={{ flex: 1 }}><Button small icon="arrow-undo" title={t.return} onPress={() => { setReturning(r.id); setProblem(null); }} /></View>
            </ButtonRow>
          )}
          {returning === r.id && (
            <View style={{ gap: 8 }}>
              <Field label={t.returnReason} value={reason} onChangeText={setReason} multiline />
              <Notice tone="danger" text={problem} />
              <ButtonRow>
                <View style={{ flex: 1 }}><Button small title={tx.common.cancel} onPress={() => setReturning(null)} /></View>
                <View style={{ flex: 1 }}><Button small icon="arrow-undo" title={t.return} variant="danger"
                  onPress={() => (reason.trim() ? act.mutate({ row: r, action: 'Return' }) : setProblem(t.reasonRequired))} loading={act.isPending} /></View>
              </ButtonRow>
            </View>
          )}
        </Card>
      ))}
    </Screen>
  );
}

const styles = themedStyles(() => ({
  row: { flexDirection: 'row', alignItems: 'center', gap: 10 },
  title: { fontSize: 15, fontWeight: '600', color: colors.text },
}));
