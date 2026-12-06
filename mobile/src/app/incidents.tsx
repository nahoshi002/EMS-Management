import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Text, View } from 'react-native';
import { api, unwrap } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { Button, Card, colors, Empty, ErrorText, Field, Loading, Muted, Notice, Screen, Tag } from '@/components/ui';
import { tx } from '@/i18n';
import { formatDateTime, isTime, parseVnDate, todayVn, vnDateTime } from '@/lib/dates';
import { themedStyles } from '@/lib/theme';

/** Giờ hiện tại theo Việt Nam dạng "dd/mm/yyyy hh:mm" (giá trị gợi ý). */
function nowText(now: Date = new Date()): string {
  const day = todayVn(now);
  const time = new Intl.DateTimeFormat('en-GB', { timeZone: 'Asia/Ho_Chi_Minh', hour: '2-digit', minute: '2-digit', hour12: false }).format(now);
  return `${day.slice(8, 10)}/${day.slice(5, 7)}/${day.slice(0, 4)} ${time}`;
}

/** "dd/mm/yyyy hh:mm" giờ Việt Nam → ISO +07:00; sai → null. */
export function parseVnDateTime(text: string): string | null {
  const [date, time] = text.trim().split(/\s+/);
  const iso = date ? parseVnDate(date) : null;
  if (!iso || !time || !isTime(time)) return null;
  return vnDateTime(iso, time);
}

/**
 * Báo cáo sự cố (FR-RSK-004, bước 4 – 2026-12-06): thời điểm, sự việc, ảnh hưởng, xử lý ban đầu; danh sách sự cố gần đây trong phạm vi quyền.
 * Phân tích, xác nhận, hành động khắc phục làm trên web.
 */
export default function IncidentsScreen() {
  const { can } = useAuth();
  const queryClient = useQueryClient();
  const [occurredAt, setOccurredAt] = useState(nowText());
  const [description, setDescription] = useState('');
  const [impact, setImpact] = useState('');
  const [initialResponse, setInitialResponse] = useState('');
  const [problem, setProblem] = useState<string | null>(null);
  const [message, setMessage] = useState<string | null>(null);
  const recent = useQuery({
    queryKey: ['incidents'],
    queryFn: () => unwrap(api.GET('/api/v1/Incident', { params: { query: { Page_Size: 20 } } })),
    enabled: can(P.incident.read),
  });
  const report = useMutation({
    mutationFn: (at: string) => unwrap(api.POST('/api/v1/Incident', {
      body: { equipmentId: null, caseId: null, occurredAt: at, description: description.trim(), impact: impact.trim(), initialResponse: initialResponse.trim() },
    })),
    onSuccess: async () => {
      setDescription('');
      setImpact('');
      setInitialResponse('');
      setOccurredAt(nowText());
      setMessage(tx.incident.sent);
      await queryClient.invalidateQueries({ queryKey: ['incidents'] });
    },
  });
  const send = () => {
    setProblem(null);
    setMessage(null);
    const at = parseVnDateTime(occurredAt);
    if (!at || !description.trim() || !impact.trim() || !initialResponse.trim()) return setProblem(tx.incident.required);
    report.mutate(at);
  };

  const t = tx.incident;
  return (
    <Screen onRefresh={() => void recent.refetch()} refreshing={recent.isRefetching}>
      <Notice tone="success" text={message} />
      {can(P.incident.report) && (
        <Card title={t.title} icon="warning">
          <Muted>{t.hint}</Muted>
          <Field label={t.occurredAt} value={occurredAt} onChangeText={setOccurredAt} testID="incident-at" />
          <Field label={t.description} value={description} onChangeText={setDescription} multiline testID="incident-description" />
          <Field label={t.impact} value={impact} onChangeText={setImpact} multiline />
          <Field label={t.initialResponse} value={initialResponse} onChangeText={setInitialResponse} multiline />
          <Notice tone="danger" text={problem} />
          <ErrorText error={report.error} />
          <Button title={t.send} icon="send" variant="primary" onPress={send} loading={report.isPending} testID="incident-send" />
        </Card>
      )}
      {can(P.incident.read) && (
        <Card title={t.recent} icon="list">
          {recent.isLoading && <Loading />}
          <ErrorText error={recent.error} />
          {!recent.isLoading && (recent.data?.items.length ?? 0) === 0 && <Empty text={t.none} />}
          {recent.data?.items.map((i) => (
            <View key={i.id} style={styles.item}>
              <View style={styles.head}>
                <Text style={styles.date}>{formatDateTime(i.occurredAt)}</Text>
                <Tag text={t.statuses[i.status] ?? i.status} tone={i.status === 'Closed' ? 'success' : i.status === 'Cancelled' ? 'default' : 'warning'} />
              </View>
              <Text style={styles.text} numberOfLines={3}>{i.description}</Text>
            </View>
          ))}
        </Card>
      )}
    </Screen>
  );
}

const styles = themedStyles(() => ({
  item: { gap: 4, paddingVertical: 10, borderBottomWidth: 1, borderBottomColor: colors.border },
  head: { flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center' },
  date: { fontSize: 13, color: colors.muted },
  text: { fontSize: 14.5, color: colors.text },
}));
