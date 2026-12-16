import { useMutation, useQuery } from '@tanstack/react-query';
import { useEffect, useState } from 'react';
import { Image, View } from 'react-native';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { IdCardCapture } from '@/components/IdCardCapture';
import { Button, Card, Chip, Empty, ErrorText, Field, InfoLine, Loading, Muted, Notice, Row, Screen, SearchBox, Tag } from '@/components/ui';
import { tx } from '@/i18n';
import {
  ATTACHMENT_CONTEXTS, getAttachmentProfile, needsEmployee, renderNameTemplate, searchEmployees, uploadAttachment,
  type AttachmentUploadResult, type EmployeeOption,
} from '@/lib/attachments';
import type { Photo } from '@/lib/face';
import { themedStyles } from '@/lib/theme';

/**
 * Tải tệp đính kèm trên app (TN-12): nơi đính kèm → nhân viên của hồ sơ (nơi gắn nhân viên, cần quyền xem nhân sự) → chụp trang giấy tờ → lưu.
 * Loại văn bản, hướng, mẫu tên theo cấu hình của nơi đính kèm; máy chủ tự trình duyệt theo chế độ duyệt của loại và cấp số khi phát hành (như web).
 * Nơi chưa cấu hình → báo dùng web (không có hộp thêm văn bản đầy đủ trên app).
 */
export default function AttachmentsScreen() {
  const t = tx.attachments;
  const { can } = useAuth();
  const [context, setContext] = useState<string | null>(null);
  const [employee, setEmployee] = useState<EmployeeOption | null>(null);
  const [search, setSearch] = useState('');
  const [name, setName] = useState('');
  const [nameTouched, setNameTouched] = useState(false);
  const [photo, setPhoto] = useState<Photo | null>(null);
  const [camera, setCamera] = useState(false);
  const [problem, setProblem] = useState<string | null>(null);
  const [result, setResult] = useState<AttachmentUploadResult | null>(null);

  const profile = useQuery({
    queryKey: ['attachmentProfile', context],
    queryFn: () => getAttachmentProfile(context!),
    enabled: !!context,
    retry: false,
  });
  const askEmployee = !!context && needsEmployee(context) && can(P.employee.read);
  const employees = useQuery({
    queryKey: ['attachmentEmployees', search.trim()],
    queryFn: () => searchEmployees(search),
    enabled: askEmployee && !employee && search.trim().length >= 2,
  });

  // Tên gợi ý theo mẫu tên của nơi đính kèm; người dùng sửa tay thì giữ chữ đã sửa.
  const suggested = renderNameTemplate(profile.data?.profile.nameTemplate, employee);
  useEffect(() => {
    if (!nameTouched) setName(suggested);
  }, [suggested, nameTouched]);

  const save = useMutation({
    mutationFn: () => uploadAttachment(context!, name.trim(), employee?.id ?? null, photo!),
    onSuccess: (r) => setResult(r),
  });

  const pick = (c: string) => {
    setContext(c);
    setEmployee(null);
    setSearch('');
    setNameTouched(false);
    setProblem(null);
    save.reset();
  };
  const reset = () => {
    setResult(null);
    setPhoto(null);
    setEmployee(null);
    setSearch('');
    setNameTouched(false);
    save.reset();
  };
  const submit = () => {
    setProblem(null);
    if (!context || !profile.data || !name.trim() || !photo) return setProblem(t.required);
    save.mutate();
  };

  if (result) {
    const number = result.entry.detail?.number;
    const text = (t.saved[result.outcome] ?? t.saved.Draft).replace('{n}', number ? ` ${number}` : '');
    const ok = result.outcome === 'Published' || result.outcome === 'Pending_Approval';
    return (
      <Screen>
        <Card title={t.title} icon="attach">
          <Notice tone={ok ? 'success' : 'warning'} text={result.message ? `${text} ${result.message}` : text} />
          <InfoLine label={t.name} value={result.entry.document.name} strong />
          <Muted>{t.code(result.entry.document.code)}</Muted>
          <Button title={t.another} icon="add" variant="primary" onPress={reset} testID="attach-another" />
        </Card>
      </Screen>
    );
  }

  const p = profile.data;
  return (
    <Screen>
      <Card title={t.title} icon="attach">
        <Muted>{t.hint}</Muted>
      </Card>

      <Card title={t.context} icon="folder-open">
        <View style={styles.chips}>
          {ATTACHMENT_CONTEXTS.map((c) => (
            <Chip key={c} label={t.contexts[c] ?? c} selected={context === c} onPress={() => pick(c)} testID={`attach-context-${c}`} />
          ))}
        </View>
        {profile.isLoading && <Loading />}
        <ErrorText error={profile.error} />
        {context && profile.isSuccess && !p && <Notice tone="warning" text={t.notConfigured} />}
        {p && <Tag tone="primary" icon="document-text" text={t.profile(`${p.typeSymbol} – ${p.typeName}`, t.numberModes[p.numberMode] ?? p.numberMode)} />}
      </Card>

      {p && askEmployee && (
        <Card title={t.employee} icon="person">
          {employee ? (
            <Row title={`${employee.code} · ${employee.name}`} icon="person-circle" right={<Button small title={t.clear} onPress={() => setEmployee(null)} />} last />
          ) : (
            <>
              <SearchBox value={search} onChangeText={setSearch} placeholder={t.employeeSearch} testID="attach-employee-search" />
              {employees.isLoading && <Loading />}
              {employees.data?.length === 0 && <Empty text={t.employeeNone} />}
              {employees.data?.map((e, i) => (
                <Row key={e.id} title={`${e.code} · ${e.name}`} icon="person" onPress={() => { setEmployee(e); setSearch(''); }}
                  last={i === employees.data.length - 1} testID={`attach-employee-${e.code}`} />
              ))}
              <Muted>{t.employeeOptional}</Muted>
            </>
          )}
        </Card>
      )}

      {p && (
        <Card title={t.shoot} icon="camera">
          {photo ? (
            <>
              <Image source={{ uri: photo.uri }} style={styles.preview} resizeMode="contain" accessibilityLabel={t.photoReady} />
              <Tag tone="success" icon="checkmark-circle" text={t.photoReady} />
              <Button title={t.reshoot} icon="camera-reverse" onPress={() => setCamera(true)} testID="attach-reshoot" />
            </>
          ) : (
            <Button title={t.shoot} icon="camera" variant="primary" big onPress={() => setCamera(true)} testID="attach-shoot" />
          )}
          <Field label={t.name} value={name} onChangeText={(v) => { setName(v); setNameTouched(true); }} maxLength={255} testID="attach-name" />
          <Notice tone="danger" text={problem} />
          <ErrorText error={save.error} />
          <Button title={t.save} icon="cloud-upload" variant="primary" onPress={submit} loading={save.isPending} testID="attach-save" />
        </Card>
      )}

      <IdCardCapture visible={camera} mode="document" frame="page" documentTitle={t.shootTitle} documentHint={t.shootHint}
        onCancel={() => setCamera(false)} onDocument={(shot) => { setPhoto(shot); setCamera(false); }} />
    </Screen>
  );
}

const styles = themedStyles(() => ({
  chips: { flexDirection: 'row', flexWrap: 'wrap', gap: 8 },
  preview: { width: '100%', height: 220, borderRadius: 10, backgroundColor: '#0000000d' },
}));
