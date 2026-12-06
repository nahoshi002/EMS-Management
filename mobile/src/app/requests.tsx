import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useEffect, useState } from 'react';
import { Image, Text, View } from 'react-native';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { Button, Card, Chip, colors, Empty, ErrorText, Field, Loading, Muted, Notice, Screen, Tag } from '@/components/ui';
import { IdCardCapture, type IdCardResult } from '@/components/IdCardCapture';
import { BankAccountCard } from '@/components/BankAccountCard';
import { tx } from '@/i18n';
import { formatDate, formatDateTime, parseVnDate } from '@/lib/dates';
import { submitIdentityAndSend, type IdentityCheck } from '@/lib/identity';
import { themedStyles } from '@/lib/theme';

const FIELDS = ['Name', 'BirthDate', 'Email', 'Phone', 'IdentityNumber'] as const;
type FieldName = (typeof FIELDS)[number];
type Request = Schemas['EmployeeChangeRequestViewDto'];

/** Giá trị hiển thị/nhập của một trường (ngày sinh dạng dd/mm/yyyy trên app, máy chủ nhận yyyy-mm-dd). */
const shown = (field: FieldName, value: string | null | undefined) => (field === 'BirthDate' ? formatDate(value ?? null) : (value ?? ''));

/** Các trường đổi so với hồ sơ hiện tại → { Trường: giá trị mới } như bản web (FR-HR-008). null = ngày không hợp lệ. */
export function changedFields(current: Record<FieldName, string>, next: Record<FieldName, string>): Record<string, string> | null {
  const changes: Record<string, string> = {};
  for (const f of FIELDS) {
    const value = next[f].trim();
    if (value === current[f].trim()) continue;
    if (f === 'BirthDate' && value !== '') {
      const iso = parseVnDate(value);
      if (!iso) return null;
      changes[f] = iso;
    } else changes[f] = value;
  }
  return changes;
}

/**
 * Đề nghị sửa thông tin cá nhân (FR-HR-008, bước 4 – 2026-12-06): lập đề nghị và trình duyệt ngay; hồ sơ gốc chỉ đổi khi Nhân sự duyệt.
 * Đề nghị cần chứng từ (vd đổi họ tên, CCCD) giữ ở nháp – tải chứng từ trên web.
 * Xác thực CCCD (bước 6 – 2026-12-06, Android và iOS): quét QR + chụp hai mặt thẻ; ảnh thẻ là chứng từ nên trình duyệt ngay.
 */
export default function RequestsScreen() {
  const { me } = useAuth();
  const queryClient = useQueryClient();
  const profile = useQuery({ queryKey: ['myProfile'], queryFn: () => unwrap(api.GET('/api/v1/My_Profile')), enabled: !!me?.employeeId, retry: false });
  const e = profile.data?.employee;
  const current: Record<FieldName, string> = {
    Name: e?.name ?? '', BirthDate: shown('BirthDate', e?.birthDate), Email: e?.email ?? '', Phone: e?.phone ?? '', IdentityNumber: e?.identityNumber ?? '',
  };
  const [values, setValues] = useState(current);
  const [reason, setReason] = useState('');
  const [problem, setProblem] = useState<string | null>(null);
  const [message, setMessage] = useState<string | null>(null);
  useEffect(() => {
    if (e) setValues(current);
  }, [e?.id, e?.rowVersion]); // eslint-disable-line react-hooks/exhaustive-deps

  const refresh = () => queryClient.invalidateQueries({ queryKey: ['myProfile'] });
  const [capturing, setCapturing] = useState(false);
  const [card, setCard] = useState<IdCardResult | null>(null);
  const [updateProfile, setUpdateProfile] = useState(true);
  const [checked, setChecked] = useState<IdentityCheck | null>(null);
  const identity = useMutation({
    mutationFn: (c: IdCardResult) => submitIdentityAndSend({ ...c, updateProfile }),
    onSuccess: async (result) => {
      setCard(null);
      setChecked(result);
      setMessage(tx.identity.sent);
      await refresh();
    },
    onSettled: () => void refresh(), // lỗi lúc trình duyệt: đề nghị vẫn tạo ở nháp – hiện trong danh sách để trình lại
  });
  const resend = useMutation({
    mutationFn: (r: Request) => unwrap(api.POST('/api/v1/Employee_Change_Request/{id}/Submit', { params: { path: { id: r.request.id } } })),
    onSuccess: async () => {
      setMessage(tx.requests.sent);
      await refresh();
    },
  });
  const send = useMutation({
    mutationFn: async (changes: Record<string, string>) => {
      const created = await unwrap(api.POST('/api/v1/Employee_Change_Request', { body: { changes, reason: reason.trim() } }));
      if (created.needsEvidence) return created;
      await unwrap(api.POST('/api/v1/Employee_Change_Request/{id}/Submit', { params: { path: { id: created.request.id } } }));
      return created;
    },
    onSuccess: async (created) => {
      setReason('');
      setMessage(created.needsEvidence ? tx.requests.needsEvidence : tx.requests.sent);
      await refresh();
    },
  });
  const cancel = useMutation({
    mutationFn: (r: Request) =>
      unwrap(api.POST('/api/v1/Employee_Change_Request/{id}/Cancel', { params: { path: { id: r.request.id } }, headers: ifMatch(r.rowVersion ?? r.request.rowVersion) })),
    onSuccess: async () => {
      setMessage(tx.requests.cancelled);
      await refresh();
    },
  });

  const submit = () => {
    setProblem(null);
    setMessage(null);
    const changes = changedFields(current, values);
    if (changes === null) return setProblem(tx.requests.invalidDate);
    if (Object.keys(changes).length === 0) return setProblem(tx.requests.noChange);
    if (!reason.trim()) return setProblem(tx.requests.reasonRequired);
    send.mutate(changes);
  };

  if (profile.isLoading) return <Screen><Loading /></Screen>;
  const requests = [...(profile.data?.changeRequests ?? [])].sort((a, b) => b.request.createdAt.localeCompare(a.request.createdAt));
  return (
    <Screen onRefresh={() => void profile.refetch()} refreshing={profile.isRefetching}>
      <ErrorText error={profile.error} />
      <Notice tone="success" text={message} />
      <Card title={tx.requests.new} icon="create">
        <Muted>{tx.requests.hint}</Muted>
        {FIELDS.map((f) => (
          <Field key={f} label={tx.requests.fields[f]} value={values[f]} onChangeText={(v) => setValues((s) => ({ ...s, [f]: v }))}
            keyboardType={f === 'Phone' || f === 'IdentityNumber' ? 'phone-pad' : f === 'Email' ? 'email-address' : 'default'}
            autoCapitalize={f === 'Email' ? 'none' : 'sentences'} testID={`request-${f}`} />
        ))}
        <Field label={tx.requests.reason} value={reason} onChangeText={setReason} multiline testID="request-reason" />
        <Notice tone="danger" text={problem} />
        <ErrorText error={send.error} />
        <Button title={tx.requests.send} icon="send" variant="primary" onPress={submit} loading={send.isPending} testID="request-send" />
      </Card>

      <Card title={tx.identity.title} icon="card">
        <Muted>{tx.identity.hint}</Muted>
        {card ? (
          <>
            <View style={styles.photos}>
              <Image source={{ uri: card.front.uri }} style={styles.photo} accessibilityLabel={tx.identity.front} />
              <Image source={{ uri: card.back.uri }} style={styles.photo} accessibilityLabel={tx.identity.back} />
            </View>
            <Notice tone={card.qr ? 'success' : 'warning'} text={card.qr ? tx.identity.qrOk : tx.identity.qrMissing} />
            <Chip label={tx.identity.updateProfile} selected={updateProfile} onPress={() => setUpdateProfile((v) => !v)} testID="id-update-profile" />
            <ErrorText error={identity.error} />
            <Button title={tx.identity.send} icon="send" variant="primary" onPress={() => identity.mutate(card)} loading={identity.isPending} testID="id-send" />
            <Button title={tx.identity.retake} icon="camera-reverse" onPress={() => setCapturing(true)} disabled={identity.isPending} />
          </>
        ) : (
          <Button title={tx.identity.start} icon="camera" variant="primary" onPress={() => { setChecked(null); setMessage(null); setCapturing(true); }} testID="id-start" />
        )}
        {checked && checked.differences.length > 0 && (
          <View style={{ gap: 2 }}>
            <Text style={styles.change}>{tx.identity.differences}</Text>
            {checked.differences.map((d) => (
              <Text key={d.field} style={styles.change}>{`${tx.requests.fields[d.field] ?? d.field}: ${shown(d.field as FieldName, d.profileValue) || '—'} → ${shown(d.field as FieldName, d.cardValue) || '—'}`}</Text>
            ))}
          </View>
        )}
      </Card>
      <IdCardCapture visible={capturing} onCancel={() => setCapturing(false)} onDone={(c) => { setCapturing(false); setCard(c); }} />
      {/* Tài khoản nhận lương (bước 7): khai khi không còn đề nghị mở (máy chủ cũng chặn). */}
      <BankAccountCard canDeclare={!requests.some((r) => r.request.status === 'Draft' || r.request.status === 'Pending_Approval')} />

      <Card title={tx.requests.mine} icon="list">
        {requests.length === 0 && <Empty text={tx.requests.none} />}
        <ErrorText error={cancel.error} />
        <ErrorText error={resend.error} />
        {requests.map((r) => (
          <View key={r.request.id} style={styles.item}>
            <View style={styles.head}>
              <Text style={styles.date}>{formatDateTime(r.request.createdAt)}</Text>
              {r.identityCheck && <Tag text={tx.identity.tag} tone="primary" icon="card" />}
              {r.bankAccount && <Tag text={tx.bank.tag} tone="primary" icon="card-outline" />}
              <Tag text={tx.requests.statuses[r.request.status] ?? r.request.status}
                tone={r.request.status === 'Approved' ? 'success' : r.request.status === 'Cancelled' ? 'default' : 'warning'} />
            </View>
            {r.items.map((i) => (
              <Text key={i.field} style={styles.change}>{`${tx.requests.fields[i.field] ?? i.field}: ${shown(i.field as FieldName, i.oldValue) || '—'} → ${shown(i.field as FieldName, i.newValue) || '—'}`}</Text>
            ))}
            <Muted>{r.request.reason}</Muted>
            {r.request.status === 'Draft' && r.needsEvidence && !r.evidenceFileName && <Notice tone="warning" text={tx.requests.needsEvidence} />}
            {r.request.status === 'Draft' && r.evidenceFileName && (
              <Button small icon="send" title={tx.requests.send} variant="primary" onPress={() => resend.mutate(r)} loading={resend.isPending && resend.variables === r} />
            )}
            {r.request.status === 'Draft' && (
              <Button small icon="close" title={tx.requests.cancel} variant="danger" onPress={() => cancel.mutate(r)} loading={cancel.isPending && cancel.variables === r} />
            )}
          </View>
        ))}
      </Card>
    </Screen>
  );
}

const styles = themedStyles(() => ({
  item: { gap: 4, paddingVertical: 10, borderBottomWidth: 1, borderBottomColor: colors.border },
  head: { flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center' },
  date: { fontSize: 13, color: colors.muted },
  change: { fontSize: 14.5, color: colors.text },
  photos: { flexDirection: 'row', gap: 8 },
  photo: { flex: 1, aspectRatio: 1.585, borderRadius: 8, backgroundColor: colors.border },
}));
