import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { router } from 'expo-router';
import { useMemo, useState } from 'react';
import { Text, View } from 'react-native';
import { api, unwrap, type Schemas } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { Button, ButtonRow, Card, colors, Empty, ErrorText, Field, IconBubble, InfoLine, Loading, Muted, Notice, Screen, Segmented, Tag, SearchBox, ShowMore } from '@/components/ui';
import { formatDate, formatDateTime, formatRelative } from '@/lib/dates';
import { DocumentOpenError, formatSize, openDocumentVersion } from '@/lib/documents';
import { tx } from '@/i18n';
import { useSearchList, usePullRefresh } from '@/lib/listSearch';
import { themedStyles } from '@/lib/theme';

type Task = Schemas['WorkflowTaskQueueItemDto'];
type Decision = 'Approved' | 'Rejected' | 'Returned';
type Tab = 'approvals' | 'reads' | 'assignments';

/** Tab Việc của tôi: việc chờ duyệt (SYS), văn bản cần xác nhận đọc, văn bản được giao xử lý – chọn nhóm ở thanh trên, tự mở nhóm có việc. */
export default function WorkScreen() {
  const { can } = useAuth();
  const queryClient = useQueryClient();
  const canDecide = can(P.workflowTask.decide);
  const tasks = useQuery({
    queryKey: ['tasks'],
    queryFn: () => unwrap(api.GET('/api/v1/Workflow_Task', { params: { query: { Status: 'Pending' } } })),
    enabled: canDecide,
  });
  const reads = useQuery({ queryKey: ['myReads'], queryFn: () => unwrap(api.GET('/api/v1/Document_Read_Requirement/Mine')) });
  const assignments = useQuery({ queryKey: ['myAssignments'], queryFn: () => unwrap(api.GET('/api/v1/Document_Assignment/Mine')) });
  const [message, setMessage] = useState<string | null>(null);
  const [picked, setPicked] = useState<Tab | null>(null);

  const open = useMemo(() => (assignments.data ?? []).filter((a) => a.assignment.status === 'Open'), [assignments.data]);
  const counts: Record<Tab, number> = { approvals: tasks.data?.length ?? 0, reads: reads.data?.length ?? 0, assignments: open.length };
  const tabs: Tab[] = canDecide ? ['approvals', 'reads', 'assignments'] : ['reads', 'assignments'];
  const tab = picked ?? tabs.find((t) => counts[t] > 0) ?? tabs[0];
  // Tìm + "Xem thêm" đồng nhất (2026-11-28): mỗi thẻ một ô tìm.
  const taskList = useSearchList(tasks.data, { text: (t) => tx.work.resourceTypes[t.resourceType] ?? t.resourceType });
  const readList = useSearchList(reads.data);
  const assignList = useSearchList(open);
  const current = tab === 'approvals' ? taskList : tab === 'reads' ? readList : assignList;
  const pull = usePullRefresh(tasks.refetch, reads.refetch, assignments.refetch);

  const done = async (text: string, key: string) => {
    setMessage(text);
    await queryClient.invalidateQueries({ queryKey: [key] });
    await queryClient.invalidateQueries({ queryKey: ['dashboard'] });
  };
  const confirmRead = useMutation({
    mutationFn: (versionId: string) => unwrap(api.POST('/api/v1/Document_Version/{id}/Read', { params: { path: { id: versionId } } })),
    onSuccess: () => done(tx.work.readDone, 'myReads'),
  });

  return (
    <Screen {...pull}>
      <Segmented value={tab} onChange={(t) => { setPicked(t); setMessage(null); }}
        options={tabs.map((t) => ({ value: t, label: counts[t] > 0 ? `${tx.work.tabs[t]} (${counts[t]})` : tx.work.tabs[t] }))} />
      <Notice tone="success" text={message} />
      {current.all > 0 && (
        <SearchBox testID="work-search" value={current.search} onChangeText={current.setSearch} count={{ shown: current.total, total: current.all }} />
      )}
      {current.all > 0 && current.total === 0 && <Muted>{tx.common.noMatch}</Muted>}

      {tab === 'approvals' && (
        <>
          {tasks.isLoading && <Loading />}
          <ErrorText error={tasks.error} />
          {!tasks.isLoading && counts.approvals === 0 && <Card><Empty text={tx.work.noneApprovals} icon="checkmark-done-circle-outline" /></Card>}
          {taskList.visible.map((t) => <TaskItem key={t.task.id} item={t} onDone={() => void done(tx.work.decided, 'tasks')} />)}
          <ShowMore remaining={taskList.remaining} onPress={taskList.more} />
        </>
      )}

      {tab === 'reads' && (
        <>
          {reads.isLoading && <Loading />}
          <ErrorText error={reads.error ?? confirmRead.error} />
          {!reads.isLoading && counts.reads === 0 && <Card><Empty text={tx.work.noneReads} icon="reader-outline" /></Card>}
          {counts.reads > 0 && <Muted>{tx.work.readHint}</Muted>}
          {readList.visible.map((r) => (
            <Card key={r.requirementId}>
              <DocHeader code={r.documentCode} name={r.documentName}
                meta={[tx.work.version(r.versionNumber), r.dueDate ? tx.work.due(formatDate(r.dueDate)) : null].filter(Boolean).join(' · ')} />
              <OpenFileButton versionId={r.documentVersionId} fileName={r.fileName} mimeType={r.mimeType} sizeBytes={r.sizeBytes} />
              <Button title={tx.work.confirmRead} icon="checkmark-circle" variant="primary" onPress={() => confirmRead.mutate(r.documentVersionId)}
                loading={confirmRead.isPending && confirmRead.variables === r.documentVersionId} />
            </Card>
          ))}
          <ShowMore remaining={readList.remaining} onPress={readList.more} />
        </>
      )}

      {tab === 'assignments' && (
        <>
          {assignments.isLoading && <Loading />}
          <ErrorText error={assignments.error} />
          {!assignments.isLoading && counts.assignments === 0 && <Card><Empty text={tx.work.noneAssignments} icon="folder-open-outline" /></Card>}
          {assignList.visible.map((a) => <AssignmentItem key={a.assignment.id} item={a} onDone={() => void done(tx.work.reported, 'myAssignments')} />)}
          <ShowMore remaining={assignList.remaining} onPress={assignList.more} />
        </>
      )}
    </Screen>
  );
}

function DocHeader({ code, name, meta, right }: { code: string; name: string; meta?: string; right?: React.ReactNode }) {
  return (
    <View style={styles.head}>
      <IconBubble name="document-text" />
      <View style={{ flex: 1 }}>
        <Text style={styles.title}>{name}</Text>
        <Text style={styles.sub}>{[code, meta].filter(Boolean).join(' · ')}</Text>
      </View>
      {right}
    </View>
  );
}

function TaskItem({ item, onDone }: { item: Task; onDone: () => void }) {
  const [reason, setReason] = useState('');
  const [open, setOpen] = useState(false);
  const decide = useMutation({
    mutationFn: (decision: Decision) =>
      unwrap(api.POST('/api/v1/Workflow_Task/{id}/Decide', { params: { path: { id: item.task.id } }, body: { decision, reason: reason.trim() || null } })),
    onSuccess: onDone,
  });
  const needReason = (d: Decision) => d !== 'Approved' && reason.trim() === '';
  const run = (d: Decision) => (needReason(d) ? setOpen(true) : decide.mutate(d));
  return (
    <Card>
      <View testID={`task-${item.task.id}`} style={{ gap: 8 }}>
        <View style={styles.head}>
          <IconBubble name="git-pull-request" tone="warning" />
          <View style={{ flex: 1 }}>
            <Text style={styles.title}>{tx.work.resourceTypes[item.resourceType] ?? item.resourceType}</Text>
            <Text style={styles.sub}>{`${tx.work.step(item.task.stepCode)} · ${formatRelative(item.task.createdAt)}`}</Text>
          </View>
          {item.viaDelegationId && <Tag text={tx.work.delegated} tone="primary" />}
        </View>
        <InfoLine label={tx.work.received} value={formatDateTime(item.task.createdAt)} />
        <Button small icon="document-text-outline" title={tx.approval.open} onPress={() => router.push({ pathname: '/approval', params: { id: item.task.id } })} testID={`task-open-${item.task.id}`} />
        {open && <Field label={tx.work.reason} hint={tx.work.reasonRequired} value={reason} onChangeText={setReason} multiline />}
        <ErrorText error={decide.error} />
        <ButtonRow>
          <View style={{ flex: 1 }}><Button title={tx.work.approve} icon="checkmark" variant="success" onPress={() => run('Approved')} loading={decide.isPending} /></View>
          <View style={{ flex: 1 }}><Button title={tx.work.return} icon="arrow-undo" onPress={() => run('Returned')} disabled={decide.isPending} /></View>
          <View style={{ flex: 1 }}><Button title={tx.work.reject} icon="close" variant="danger" onPress={() => run('Rejected')} disabled={decide.isPending} /></View>
        </ButtonRow>
      </View>
    </Card>
  );
}

function AssignmentItem({ item, onDone }: { item: Schemas['AssignmentViewDto']; onDone: () => void }) {
  const [result, setResult] = useState('');
  const complete = useMutation({
    mutationFn: () => unwrap(api.POST('/api/v1/Document_Assignment/{id}/Complete', { params: { path: { id: item.assignment.id } }, body: { result: result.trim() } })),
    onSuccess: onDone,
  });
  return (
    <Card>
      <DocHeader code={item.documentCode} name={item.documentName}
        right={item.overdue ? <Tag text={tx.work.overdue} tone="danger" icon="alarm" />
          : item.assignment.dueDate ? <Tag text={tx.work.due(formatDate(item.assignment.dueDate))} tone="warning" /> : undefined} />
      {item.assignment.instruction ? <Notice tone="primary" text={item.assignment.instruction} /> : null}
      {item.latestVersionId
        ? <OpenFileButton versionId={item.latestVersionId} fileName={item.latestFileName ?? ''} mimeType={item.latestMimeType ?? 'application/octet-stream'} sizeBytes={item.latestSizeBytes ?? 0} />
        : <Muted>{tx.work.noFile}</Muted>}
      <Field label={tx.work.result} value={result} onChangeText={setResult} multiline />
      <ErrorText error={complete.error} />
      <Button title={tx.work.report} icon="send" variant="primary" onPress={() => complete.mutate()} disabled={result.trim() === ''} loading={complete.isPending} />
    </Card>
  );
}

/** Tải và mở tệp văn bản bằng trình xem của máy (máy chủ kiểm quyền, ghi nhật ký tải). */
function OpenFileButton({ versionId, fileName, mimeType, sizeBytes }: { versionId: string; fileName: string; mimeType: string; sizeBytes: number }) {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const open = async () => {
    setBusy(true);
    setError(null);
    try {
      await openDocumentVersion(versionId, fileName, mimeType);
    } catch (e) {
      setError(e instanceof DocumentOpenError ? e.message : tx.errors.unknown);
    } finally {
      setBusy(false);
    }
  };
  return (
    <View style={{ gap: 6 }}>
      <Button testID={`open-${versionId}`} icon="document-attach-outline" title={tx.work.openFile(fileName, formatSize(sizeBytes))} onPress={() => void open()} loading={busy} />
      <Notice tone="danger" text={error} />
    </View>
  );
}

const styles = themedStyles(() => ({
  head: { flexDirection: 'row', alignItems: 'center', gap: 12 },
  title: { fontSize: 15.5, fontWeight: '700', color: colors.text },
  sub: { fontSize: 13, color: colors.muted, marginTop: 2 },
}));
