import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, Image, Modal, Segmented, Space, Spin, Tag, Typography } from 'antd';
import { useEffect, useState } from 'react';
import { api, ifMatch, rawFetch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { formatDateTime } from '@/shared/dates';
import { ReasonModal } from '@/shared/FormModal';
import { ConfirmButton } from '@/shared/PageParts';
import { useApiMutation } from '@/shared/useApiMutation';
import { ClientTable } from '@/shared/ClientTable';
import { tx } from '@/i18n';

type Profile = Schemas['FaceProfileListItemDto'];
const t = tx.time.face;
const STATUSES = ['Pending', 'Active', 'Rejected', 'Revoked'] as const;

/**
 * Ảnh sinh trắc cần đăng nhập (chấm công khuôn mặt, 2026-12-06): tải bằng token khi mở hộp xem (mỗi lần mở máy chủ ghi nhật ký), không lưu đệm,
 * thu hồi URL khi đóng.
 */
export function AuthImageModal({ path, title, note, onClose }: { path: string | null; title: string; note: string; onClose: () => void }) {
  const [url, setUrl] = useState<string | null>(null);
  const [error, setError] = useState<unknown>(null);
  useEffect(() => {
    if (!path) return undefined;
    let revoked = false;
    let objectUrl: string | null = null;
    setUrl(null);
    setError(null);
    rawFetch(path, { cache: 'no-store' })
      .then((r) => r.blob())
      .then((blob) => {
        if (revoked) return;
        objectUrl = URL.createObjectURL(blob);
        setUrl(objectUrl);
      })
      .catch((e: unknown) => !revoked && setError(e));
    return () => {
      revoked = true;
      if (objectUrl) URL.revokeObjectURL(objectUrl);
    };
  }, [path]);
  return (
    <Modal open={path !== null} title={title} footer={null} onCancel={onClose} destroyOnHidden>
      <Typography.Paragraph type="secondary">{note}</Typography.Paragraph>
      {error ? <Alert type="error" showIcon message={errorMessage(error)} /> : url ? <Image src={url} alt={title} preview={false} style={{ maxWidth: '100%' }} /> : <Spin />}
    </Modal>
  );
}

/**
 * Mẫu khuôn mặt chấm công (2026-12-06, quyền TIME.Face.Manage): nhân viên tự đăng ký trên app; người có quyền duyệt / từ chối / thu hồi (có lý do),
 * xem ảnh mẫu (ghi nhật ký). Không tự duyệt mẫu của chính mình (máy chủ chặn).
 */
export function FaceProfilesPage() {
  const { can } = useAuth();
  const [status, setStatus] = useState<string>('Pending');
  const [deciding, setDeciding] = useState<{ profile: Profile; action: 'Reject' | 'Revoke' } | null>(null);
  const [viewing, setViewing] = useState<Profile | null>(null);
  const q = useQuery({
    queryKey: ['faceProfile', status],
    queryFn: () => unwrap(api.GET('/api/v1/Face_Profile', { params: { query: status === 'all' ? {} : { Status: status as (typeof STATUSES)[number] } } })),
  });
  const approve = useApiMutation(
    (p: Profile) => unwrap(api.POST('/api/v1/Face_Profile/{id}/Approve', { params: { path: { id: p.id } }, body: { note: null }, headers: ifMatch(p.rowVersion) })),
    { invalidate: [['faceProfile']], success: t.approved },
  );
  return (
    <Card title={t.title}>
      <Typography.Paragraph type="secondary">{t.hint}</Typography.Paragraph>
      <Segmented value={status} onChange={(v) => setStatus(v)} style={{ marginBottom: 12 }}
        options={[...STATUSES.map((s) => ({ value: s, label: t.statuses[s] })), { value: 'all', label: t.all }]} />
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      <ClientTable<Profile>
        rowKey="id"
        size="small"
        loading={q.isFetching}
        dataSource={q.data ?? []}
        columns={[
          { title: t.employee, render: (_, p) => `${p.employeeCode} – ${p.employeeName}` },
          { title: t.status, render: (_, p) => <Tag color={p.status === 'Active' ? 'green' : p.status === 'Pending' ? 'gold' : 'default'}>{t.statuses[p.status] ?? p.status}</Tag> },
          { title: t.quality, render: (_, p) => `${Math.round(p.quality * 100)}%` },
          { title: t.createdAt, render: (_, p) => formatDateTime(p.createdAt) },
          { title: t.decided, render: (_, p) => <span style={{ fontSize: 12 }}>{[p.decidedAt ? formatDateTime(p.decidedAt) : null, p.decisionNote].filter(Boolean).join(' · ')}</span> },
          {
            title: '',
            render: (_, p) => (
              <Space wrap>
                <Button size="small" onClick={() => setViewing(p)}>{t.photo}</Button>
                {can(P.face.manage) && p.status === 'Pending' && (
                  <>
                    <ConfirmButton title={`${t.approve}?`} onConfirm={() => approve.mutate(p)}>{t.approve}</ConfirmButton>
                    <Button size="small" danger onClick={() => setDeciding({ profile: p, action: 'Reject' })}>{t.reject}</Button>
                  </>
                )}
                {can(P.face.manage) && (p.status === 'Active' || p.status === 'Pending') && (
                  <Button size="small" danger type="link" onClick={() => setDeciding({ profile: p, action: 'Revoke' })}>{t.revoke}</Button>
                )}
              </Space>
            ),
          },
        ]}
      />
      <ReasonModal
        open={deciding !== null}
        title={deciding ? `${deciding.action === 'Reject' ? t.reject : t.revoke} · ${deciding.profile.employeeCode} – ${deciding.profile.employeeName}` : ''}
        okText={deciding?.action === 'Reject' ? t.reject : t.revoke}
        onSubmit={(note) => deciding!.action === 'Reject'
          ? unwrap(api.POST('/api/v1/Face_Profile/{id}/Reject', { params: { path: { id: deciding!.profile.id } }, body: { note }, headers: ifMatch(deciding!.profile.rowVersion) }))
          : unwrap(api.POST('/api/v1/Face_Profile/{id}/Revoke', { params: { path: { id: deciding!.profile.id } }, body: { note }, headers: ifMatch(deciding!.profile.rowVersion) }))}
        invalidate={[['faceProfile']]}
        onClose={() => setDeciding(null)}
      />
      <AuthImageModal path={viewing ? `/api/v1/Face_Profile/${viewing.id}/Photo` : null} title={viewing ? `${t.photo} · ${viewing.employeeCode}` : ''}
        note={t.photoAudit} onClose={() => setViewing(null)} />
    </Card>
  );
}
