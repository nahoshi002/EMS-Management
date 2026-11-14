import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { View } from 'react-native';
import { api, unwrap, type Schemas } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { Button, Card, Empty, ErrorText, Field, Loading, Muted, Notice, Row, Screen, Tag } from '@/components/ui';
import { formatDate, formatDateTime } from '@/lib/dates';
import { DocumentOpenError, formatSize, openDocumentVersion } from '@/lib/documents';
import { vi } from '@/i18n/vi';

type Task = Schemas['WorkflowTaskQueueItemDto'];
type Decision = 'Approved' | 'Rejected' | 'Returned';

/** Tab Việc của tôi: việc chờ duyệt (SYS), văn bản cần xác nhận đọc, văn bản được giao xử lý. */
export default function WorkScreen() {
  const { can } = useAuth();
  const queryClient = useQueryClient();
  const tasks = useQuery({
    queryKey: ['tasks'],
    queryFn: () => unwrap(api.GET('/api/v1/Workflow_Task', { params: { query: { Status: 'Pending' } } })),
    enabled: can(P.workflowTask.decide),
  });
  const reads = useQuery({ queryKey: ['myReads'], queryFn: () => unwrap(api.GET('/api/v1/Document_Read_Requirement/Mine')) });
  const assignments = useQuery({ queryKey: ['myAssignments'], queryFn: () => unwrap(api.GET('/api/v1/Document_Assignment/Mine')) });
  const [message, setMessage] = useState<string | null>(null);

  const refresh = () => Promise.all([tasks.refetch(), reads.refetch(), assignments.refetch()]);
  const confirmRead = useMutation({
    mutationFn: (versionId: string) => unwrap(api.POST('/api/v1/Document_Version/{id}/Read', { params: { path: { id: versionId } } })),
    onSuccess: async () => {
      setMessage(vi.work.readDone);
      await queryClient.invalidateQueries({ queryKey: ['myReads'] });
    },
  });

  return (
    <Screen refreshing={tasks.isFetching || reads.isFetching || assignments.isFetching} onRefresh={() => void refresh()}>
      <Notice tone="success" text={message} />
      {can(P.workflowTask.decide) && (
        <Card title={vi.work.approvals}>
          {tasks.isLoading && <Loading />}
          <ErrorText error={tasks.error} />
          {tasks.data?.length === 0 && <Empty text={vi.work.noneApprovals} />}
          {tasks.data?.map((t) => <TaskItem key={t.task.id} item={t} onDone={() => { setMessage(vi.work.decided); void tasks.refetch(); }} />)}
        </Card>
      )}
      <Card title={vi.work.reads}>
        {reads.isLoading && <Loading />}
        <ErrorText error={reads.error ?? confirmRead.error} />
        {reads.data?.length === 0 && <Empty text={vi.work.noneReads} />}
        {(reads.data?.length ?? 0) > 0 && <Muted>{vi.work.readHint}</Muted>}
        {reads.data?.map((r) => (
          <View key={r.requirementId}>
            <Row title={`${r.documentCode} – ${r.documentName}`}
              subtitle={[vi.work.version(r.versionNumber), r.dueDate ? vi.work.due(formatDate(r.dueDate)) : null].filter(Boolean).join(' · ')} />
            <OpenFileButton versionId={r.documentVersionId} fileName={r.fileName} mimeType={r.mimeType} sizeBytes={r.sizeBytes} />
            <Button title={vi.work.confirmRead} onPress={() => confirmRead.mutate(r.documentVersionId)} loading={confirmRead.isPending && confirmRead.variables === r.documentVersionId} />
          </View>
        ))}
      </Card>
      <Card title={vi.work.assignments}>
        {assignments.isLoading && <Loading />}
        <ErrorText error={assignments.error} />
        {assignments.data?.filter((a) => a.assignment.status === 'Open').length === 0 && <Empty text={vi.work.noneAssignments} />}
        {assignments.data?.filter((a) => a.assignment.status === 'Open').map((a) => (
          <AssignmentItem key={a.assignment.id} item={a} onDone={() => { setMessage(vi.work.reported); void assignments.refetch(); }} />
        ))}
      </Card>
    </Screen>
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
    <View testID={`task-${item.task.id}`}>
      <Row title={vi.work.resourceTypes[item.resourceType] ?? item.resourceType} subtitle={`${vi.work.step(item.task.stepCode)} · ${formatDateTime(item.task.createdAt)}`} />
      {open && <Field label={vi.work.reason} hint={vi.work.reasonRequired} value={reason} onChangeText={setReason} multiline />}
      <ErrorText error={decide.error} />
      <View style={{ flexDirection: 'row', gap: 8, marginTop: 6 }}>
        <View style={{ flex: 1 }}><Button title={vi.work.approve} variant="primary" onPress={() => run('Approved')} loading={decide.isPending} /></View>
        <View style={{ flex: 1 }}><Button title={vi.work.return} onPress={() => run('Returned')} disabled={decide.isPending} /></View>
        <View style={{ flex: 1 }}><Button title={vi.work.reject} variant="danger" onPress={() => run('Rejected')} disabled={decide.isPending} /></View>
      </View>
    </View>
  );
}

function AssignmentItem({ item, onDone }: { item: Schemas['AssignmentViewDto']; onDone: () => void }) {
  const [result, setResult] = useState('');
  const complete = useMutation({
    mutationFn: () => unwrap(api.POST('/api/v1/Document_Assignment/{id}/Complete', { params: { path: { id: item.assignment.id } }, body: { result: result.trim() } })),
    onSuccess: onDone,
  });
  return (
    <View>
      <Row title={`${item.documentCode} – ${item.documentName}`} subtitle={item.assignment.instruction}
        right={item.overdue ? <Tag text={vi.work.overdue} tone="danger" /> : item.assignment.dueDate ? <Tag text={vi.work.due(formatDate(item.assignment.dueDate))} /> : undefined} />
      {item.latestVersionId
        ? <OpenFileButton versionId={item.latestVersionId} fileName={item.latestFileName ?? ''} mimeType={item.latestMimeType ?? 'application/octet-stream'} sizeBytes={item.latestSizeBytes ?? 0} />
        : <Muted>{vi.work.noFile}</Muted>}
      <Field label={vi.work.result} value={result} onChangeText={setResult} multiline />
      <ErrorText error={complete.error} />
      <Button title={vi.work.report} onPress={() => complete.mutate()} disabled={result.trim() === ''} loading={complete.isPending} />
    </View>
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
      setError(e instanceof DocumentOpenError ? e.message : vi.errors.unknown);
    } finally {
      setBusy(false);
    }
  };
  return (
    <View style={{ marginBottom: 6 }}>
      <Button testID={`open-${versionId}`} title={vi.work.openFile(fileName, formatSize(sizeBytes))} onPress={() => void open()} loading={busy} />
      <Notice tone="danger" text={error} />
    </View>
  );
}
