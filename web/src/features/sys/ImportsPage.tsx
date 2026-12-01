import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Alert, App, Button, Card, Descriptions, Select, Space, Table, Tag, Upload } from 'antd';
import { useState } from 'react';
import { api, downloadFile, ifMatch, rawFetch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { formatDateTime } from '@/shared/dates';
import { ConfirmButton, ListToolbar } from '@/shared/PageParts';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { useListState } from '@/shared/useListState';
import { useUrlFilters } from '@/shared/urlFilters';
import { ClientTable } from '@/shared/ClientTable';
import { tx } from '@/i18n';

type Batch = Schemas['ImportBatchDto'];
type Result = Schemas['ImportBatchResultDto'];
type BatchStatus = 'Validated' | 'Importing' | 'Completed' | 'Cancelled';

const errorsPath = (id: string) => `/api/v1/Import_Batch/${id}/Errors`;

function ResultPanel({ result }: { result: Result }) {
  return (
    <Space direction="vertical" style={{ width: '100%' }}>
      <Descriptions size="small" bordered column={4}>
        <Descriptions.Item label={tx.common.status}><StatusTag status={result.batch.status} /></Descriptions.Item>
        <Descriptions.Item label={tx.sys.rowsTotal}>{result.batch.rowsTotal}</Descriptions.Item>
        <Descriptions.Item label={tx.sys.validRows}>{result.validRows}</Descriptions.Item>
        <Descriptions.Item label={tx.sys.errorRows}>{result.errorRows}</Descriptions.Item>
      </Descriptions>
      {result.hasErrorFile && <Button size="small" onClick={() => void downloadFile(errorsPath(result.batch.id), 'loi-nhap')}>{tx.sys.errorFile}</Button>}
      {result.errors.length > 0 && (
        <ClientTable size="small" rowKey="lineNumber" pageSize={10} dataSource={result.errors} columns={[
          { title: tx.sys.line, dataIndex: 'lineNumber', width: 80 },
          { title: tx.labels.loi, dataIndex: 'errors', render: (e: string[]) => e.join('; ') },
        ]} />
      )}
    </Space>
  );
}

/** FR-SYS-006: nhập CSV UTF-8 hai bước – kiểm tra trước (chưa ghi), xác nhận gửi lại đúng tệp (so mã băm) rồi ghi dòng hợp lệ. */
export function ImportsPage() {
  const { can } = useAuth();
  const { message } = App.useApp();
  const queryClient = useQueryClient();
  const list = useListState();
  const [type, setType] = useState<string>();
  const [file, setFile] = useState<File | null>(null);
  const [result, setResult] = useState<Result | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const url = useUrlFilters();
  const [status, setStatus] = useState<BatchStatus | undefined>(() => url.get('Status') as BatchStatus | undefined);
  const types = useQuery({ queryKey: ['importBatch', 'types'], queryFn: () => unwrap(api.GET('/api/v1/Import_Batch/Types')) });
  const q = useQuery({
    queryKey: ['importBatch', 'list', list.query, status],
    queryFn: () => unwrap(api.GET('/api/v1/Import_Batch', { params: { query: { ...list.query, ...(status ? { Status: status } : {}) } } })),
  });
  const cancel = useApiMutation(
    (b: Batch) => unwrap(api.POST('/api/v1/Import_Batch/{id}/Cancel', { params: { path: { id: b.id } }, headers: ifMatch(b.rowVersion) })),
    { invalidate: [['importBatch']] },
  );
  const create = can(P.importBatch.create);
  const selected = types.data?.find((t) => t.type === type);

  const send = async (path: string, form: FormData, headers?: HeadersInit) => {
    setBusy(true);
    setError(null);
    try {
      const res = await rawFetch(path, { method: 'POST', body: form, headers });
      const r = (await res.json()) as Result;
      setResult(r);
      await queryClient.invalidateQueries({ queryKey: ['importBatch'] });
      message.success(tx.common.done);
    } catch (e) {
      setError(errorMessage(e));
    } finally {
      setBusy(false);
    }
  };
  const validate = () => {
    const form = new FormData();
    form.append('type', type!);
    form.append('file', file!);
    void send('/api/v1/Import_Batch', form);
  };
  const commit = (batch: Batch) => {
    const form = new FormData();
    form.append('file', file!);
    void send(`/api/v1/Import_Batch/${batch.id}/Commit`, form, ifMatch(batch.rowVersion));
  };

  return (
    <Space direction="vertical" size="middle" style={{ width: '100%' }}>
      {create && (
        <Card title={tx.sys.imports}>
          <Alert type="info" showIcon style={{ marginBottom: 12 }} message={tx.sys.uploadHint} />
          <Space wrap align="start">
            <Select placeholder={tx.sys.importType} style={{ width: 240 }} value={type} loading={types.isFetching}
              onChange={(v) => { setType(v); setResult(null); }}
              options={(types.data ?? []).map((t) => ({
                value: t.type,
                label: can(t.requiredPermission) ? t.type : tx.misc.needsPermission(t.type, t.requiredPermission),
                disabled: !can(t.requiredPermission),
              }))} />
            <Button type="primary" ghost disabled={!type}
              onClick={() => void downloadFile(`/api/v1/Import_Batch/Template?Type=${encodeURIComponent(type!)}&Format=xlsx`, `mau-${type}.xlsx`)}>{tx.sys.templateXlsx}</Button>
            <Button disabled={!type} onClick={() => void downloadFile(`/api/v1/Import_Batch/Template?Type=${encodeURIComponent(type!)}`, `mau-${type}.csv`)}>{tx.sys.template}</Button>
            <Upload accept=".xlsx,.csv,text/csv,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" maxCount={1} beforeUpload={(f) => { setFile(f); setResult(null); return false; }}
              onRemove={() => { setFile(null); setResult(null); }} fileList={file ? [{ uid: '1', name: file.name, status: 'done' }] : []}>
              <Button>{tx.sys.chooseFile}</Button>
            </Upload>
            <Button type="primary" loading={busy} disabled={!type || !file} onClick={validate}>{tx.sys.upload}</Button>
            {result?.batch.status === 'Validated' && result.validRows > 0 && (
              <ConfirmButton title={tx.misc.commitRows(tx.sys.commit, result.validRows)} onConfirm={() => commit(result.batch)}>{tx.sys.commit}</ConfirmButton>
            )}
          </Space>
          {selected && (
            <div style={{ marginTop: 12 }}>
              <b>{tx.sys.columns}: </b>
              {selected.columns.map((c) => <Tag key={c.name} color={c.required ? 'blue' : undefined} title={c.description}>{c.name}{c.required ? ' *' : ''}</Tag>)}
            </div>
          )}
          {error && <Alert type="error" showIcon style={{ marginTop: 12 }} message={error} />}
          {result && <div style={{ marginTop: 12 }}><ResultPanel result={result} /></div>}
        </Card>
      )}
      <Card title={tx.labels.loNhap}>
        <ListToolbar list={list} fields={q.data?.fields} onSearch={list.setSearch} searchPlaceholder={tx.common.searchImportType} onReload={() => void q.refetch()}
          exportType="Import_Batch" exportParams={{ ...list.query, Status: status }}
          filters={<Select allowClear placeholder={tx.common.status} style={{ width: 160 }} value={status} onChange={(v) => { setStatus(v); list.resetPage(); }}
            options={statusOptions(['Validated', 'Importing', 'Completed', 'Cancelled'])} />} />
        {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
        <Table<Batch> rowKey="id" loading={q.isFetching} dataSource={q.data?.items ?? []} pagination={list.pagination(q.data)} columns={list.columns([
          { title: tx.sys.importType, dataIndex: 'type', width: 160 },
          { title: tx.sys.rowsTotal, dataIndex: 'rowsTotal', width: 100 },
          { title: tx.sys.rowsAccepted, dataIndex: 'rowsAccepted', width: 110 },
          { title: tx.common.status, dataIndex: 'status', width: 130, render: (s: string) => <StatusTag status={s} /> },
          { title: tx.labels.luc, dataIndex: 'createdAt', width: 150, render: formatDateTime },
          {
            title: '', width: 240, render: (_, b) => (
              <Space wrap>
                {b.status !== 'Cancelled' && b.rowsAccepted < b.rowsTotal && (
                  <Button size="small" onClick={() => void downloadFile(errorsPath(b.id), 'loi-nhap')}>{tx.sys.errorFile}</Button>
                )}
                {create && b.status === 'Validated' && <ConfirmButton title={`${tx.shared.cancel}?`} onConfirm={() => cancel.mutate(b)}>{tx.shared.cancel}</ConfirmButton>}
              </Space>
            ),
          },
        ], q.data)} />
      </Card>
    </Space>
  );
}
