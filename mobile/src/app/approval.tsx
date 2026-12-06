import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { router, useLocalSearchParams } from 'expo-router';
import { useState } from 'react';
import { Text, View } from 'react-native';
import { api, unwrap, type Schemas } from '@/api/client';
import { Button, ButtonRow, Card, colors, ErrorText, Field, InfoLine, Loading, Muted, Notice, Screen, Tag } from '@/components/ui';
import { locale, tx } from '@/i18n';
import { formatDate, formatDateTime } from '@/lib/dates';
import { themedStyles } from '@/lib/theme';
import { enumLabel, toReadableText } from '@/lib/readable';

type Decision = 'Approved' | 'Rejected' | 'Returned';
type Field = Schemas['WorkflowTaskSummaryFieldDto'];
const FIRST = 8;

/** Giá trị một trường tóm tắt theo kiểu (máy chủ trả chuỗi chuẩn: ngày ISO, số dạng invariant, true/false). */
export function summaryValue(f: Field): string {
  const t = tx.approval;
  if (f.masked) return `•••••• (${t.masked})`;
  const v = f.value ?? '';
  switch (f.kind) {
    case 'Date': return formatDate(v);
    case 'DateTime': return formatDateTime(v);
    case 'Decimal':
    case 'Integer': return Number.isFinite(Number(v)) ? Number(v).toLocaleString(locale()) : v;
    case 'Bool': return v === 'true' ? t.yes : t.no;
    case 'Enum': return enumLabel(v);
    // Cột chữ có thể chứa JSON (công thức lương, lịch SLA…) hoặc HTML (nội dung email) → chữ đọc được.
    default: return toReadableText(v);
  }
}

/**
 * Chi tiết việc duyệt (bước 4, 2026-12-06 – chủ dự án: duyệt đầy đủ trên app): tóm tắt hồ sơ (trường nhạy cảm bị che theo quyền), lịch sử các bước,
 * rồi Duyệt / Trả bổ sung / Từ chối (từ chối, trả bổ sung bắt buộc lý do – FR-SYS-003). Máy chủ kiểm người được giao/ủy quyền và phiên bản hồ sơ.
 */
export default function ApprovalScreen() {
  const { id } = useLocalSearchParams<{ id: string }>();
  const queryClient = useQueryClient();
  const [reason, setReason] = useState('');
  const [needReason, setNeedReason] = useState(false);
  const [all, setAll] = useState(false);
  const detail = useQuery({
    queryKey: ['taskDetail', id],
    queryFn: () => unwrap(api.GET('/api/v1/Workflow_Task/{id}', { params: { path: { id: id! } } })),
    enabled: !!id,
  });
  const decide = useMutation({
    mutationFn: (decision: Decision) =>
      unwrap(api.POST('/api/v1/Workflow_Task/{id}/Decide', { params: { path: { id: id! } }, body: { decision, reason: reason.trim() || null } })),
    onSuccess: async () => {
      await Promise.all([queryClient.invalidateQueries({ queryKey: ['tasks'] }), queryClient.invalidateQueries({ queryKey: ['dashboard'] })]);
      router.back();
    },
  });
  const run = (d: Decision) => {
    if (d !== 'Approved' && reason.trim() === '') {
      setNeedReason(true);
      return;
    }
    decide.mutate(d);
  };

  if (detail.isLoading) return <Screen><Loading /></Screen>;
  const d = detail.data;
  const t = tx.approval;
  const pending = d?.item.task.status === 'Pending' && d.instanceStatus === 'In_Review';
  const fields = d ? (all ? d.summary : d.summary.slice(0, FIRST)) : [];

  return (
    <Screen onRefresh={() => void detail.refetch()} refreshing={detail.isRefetching}>
      <ErrorText error={detail.error} />
      {d && (
        <>
          <Card icon="git-pull-request" title={tx.work.resourceTypes[d.item.resourceType] ?? d.item.resourceType}
            right={d.item.viaDelegationId ? <Tag text={tx.work.delegated} tone="primary" /> : undefined}>
            <InfoLine label={tx.work.step(d.item.task.stepCode)} value={formatDateTime(d.item.task.createdAt)} />
            {d.submittedBy ? <Muted>{t.submittedBy(d.submittedBy, formatDateTime(d.submittedAt))}</Muted> : null}
          </Card>

          <Card title={t.detail} icon="document-text">
            {d.summary.length === 0 && <Muted>{t.noSummary}</Muted>}
            {fields.map((f) => (
              <View key={f.column} style={styles.field}>
                <Text style={styles.label}>{f.label}</Text>
                <Text style={[styles.value, f.masked && { color: colors.faint }]} selectable>{summaryValue(f)}</Text>
              </View>
            ))}
            {!all && d.summary.length > FIRST && <Button small title={t.showAll(d.summary.length)} onPress={() => setAll(true)} />}
          </Card>

          {d.history.length > 0 && (
            <Card title={t.history} icon="time">
              {d.history.map((h, i) => (
                <View key={i} style={styles.step}>
                  <View style={{ flex: 1 }}>
                    <Text style={styles.value}>{`${h.stepName ?? h.stepCode} · ${h.assignedTo}`}</Text>
                    {h.decidedAt ? <Text style={styles.label}>{formatDateTime(h.decidedAt)}</Text> : null}
                    {h.reason ? <Text style={styles.label}>{h.reason}</Text> : null}
                  </View>
                  <Tag text={h.decision ? (t.decisions[h.decision] ?? h.decision) : (t.taskStatus[h.status] ?? h.status)}
                    tone={h.decision === 'Approved' ? 'success' : h.decision ? 'danger' : h.status === 'Pending' ? 'warning' : 'default'} />
                </View>
              ))}
            </Card>
          )}

          {pending ? (
            <Card>
              <Field label={tx.work.reason} hint={needReason ? tx.work.reasonRequired : undefined} value={reason} onChangeText={setReason} multiline testID="approval-reason" />
              <ErrorText error={decide.error} />
              <ButtonRow>
                <View style={{ flex: 1 }}><Button title={tx.work.approve} icon="checkmark" variant="success" onPress={() => run('Approved')} loading={decide.isPending && decide.variables === 'Approved'} testID="approval-approve" /></View>
                <View style={{ flex: 1 }}><Button title={tx.work.return} icon="arrow-undo" onPress={() => run('Returned')} disabled={decide.isPending} /></View>
                <View style={{ flex: 1 }}><Button title={tx.work.reject} icon="close" variant="danger" onPress={() => run('Rejected')} disabled={decide.isPending} /></View>
              </ButtonRow>
            </Card>
          ) : (
            <Notice tone="primary" text={t.closed} />
          )}
        </>
      )}
    </Screen>
  );
}

const styles = themedStyles(() => ({
  field: { paddingVertical: 8, borderBottomWidth: 1, borderBottomColor: colors.border, gap: 2 },
  label: { fontSize: 12.5, color: colors.muted },
  value: { fontSize: 15, color: colors.text },
  step: { flexDirection: 'row', alignItems: 'center', gap: 10, paddingVertical: 8, borderBottomWidth: 1, borderBottomColor: colors.border },
}));
