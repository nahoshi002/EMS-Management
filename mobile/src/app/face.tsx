import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Text, View } from 'react-native';
import { FaceCapture, frontStep, turnStep, type CaptureStep } from '@/components/FaceCapture';
import { Button, ButtonRow, Card, ErrorText, Loading, Muted, Notice, Screen, Tag } from '@/components/ui';
import { tx } from '@/i18n';
import { enrollFace, getFaceStatus, giveConsent, issueChallenge, withdrawConsent, type FaceChallenge, type Photo } from '@/lib/face';
import { deviceInfo } from '@/lib/punch';
import { colors, themedStyles } from '@/lib/theme';

/**
 * Khuôn mặt chấm công (bước 5 – chủ dự án chốt 2026-12-06): đồng ý xử lý dữ liệu sinh trắc (NĐ 13/2023) → đăng ký 3 ảnh (thẳng, quay đầu theo thử thách
 * của máy chủ, thẳng) → chờ người có quyền duyệt. Rút đồng ý bất kỳ lúc nào (mẫu bị thu hồi). Android và iOS dùng cùng màn hình.
 */
export default function FaceScreen() {
  const queryClient = useQueryClient();
  const status = useQuery({ queryKey: ['faceStatus'], queryFn: getFaceStatus });
  const [challenge, setChallenge] = useState<FaceChallenge | null>(null);
  const [message, setMessage] = useState<string | null>(null);
  const [confirmWithdraw, setConfirmWithdraw] = useState(false);
  const refresh = (data: unknown) => queryClient.setQueryData(['faceStatus'], data);

  const consent = useMutation({ mutationFn: () => giveConsent(status.data!.consentTextVersion, deviceInfo()), onSuccess: refresh });
  const withdraw = useMutation({
    mutationFn: () => withdrawConsent(deviceInfo()),
    onSuccess: (data) => {
      refresh(data);
      setConfirmWithdraw(false);
      setMessage(tx.face.withdrawn);
    },
  });
  const start = useMutation({ mutationFn: () => issueChallenge('Enroll'), onSuccess: (c) => { setMessage(null); setChallenge(c); } });
  const enroll = useMutation({
    mutationFn: ({ nonce, photos }: { nonce: string; photos: Photo[] }) => enrollFace(nonce, [photos[0], photos[1], photos[2]]),
    onSuccess: (data) => {
      refresh(data);
      setMessage(tx.face.enrolled);
    },
  });

  if (status.isLoading) return <Screen><Loading /></Screen>;
  const s = status.data;
  const steps: CaptureStep[] = challenge ? [frontStep(), turnStep(challenge.direction), frontStep()] : [];
  const t = tx.face;
  return (
    <Screen onRefresh={() => void status.refetch()} refreshing={status.isRefetching}>
      <ErrorText error={status.error} />
      <Notice tone="success" text={message} />
      {s && (
        <>
          <Card title={t.title} icon="scan">
            <Muted>{t.hint}</Muted>
            {!s.enabled && <Notice tone="primary" text={t.off} />}
            {!s.analyzerAvailable && <Notice tone="warning" text={t.analyzerMissing} />}
            <View style={styles.row}>
              <Text style={styles.label}>{s.profileStatus ? (t.statuses[s.profileStatus] ?? s.profileStatus) : t.noProfile}</Text>
              {s.hasActiveProfile && <Tag text={t.statuses.Active} tone="success" />}
            </View>
            {s.profileNote ? <Muted>{s.profileNote}</Muted> : null}
          </Card>

          {!s.consented ? (
            <Card title={t.consentTitle} icon="shield-checkmark">
              {t.consentText.map((line, i) => <Text key={i} style={styles.bullet}>{`• ${line}`}</Text>)}
              <ErrorText error={consent.error} />
              <Button title={t.agree} icon="checkmark" variant="primary" onPress={() => consent.mutate()} loading={consent.isPending} testID="face-consent" />
            </Card>
          ) : (
            <>
              <Card title={s.profileStatus ? t.reEnroll : t.enroll} icon="camera">
                <Muted>{t.enrollHint}</Muted>
                <ErrorText error={start.error ?? enroll.error} />
                <Button title={s.profileStatus ? t.reEnroll : t.enroll} icon="camera" variant="primary" onPress={() => start.mutate()}
                  loading={start.isPending || enroll.isPending} disabled={!s.analyzerAvailable} testID="face-enroll" />
              </Card>
              <Card>
                <Notice tone="success" text={t.consented} />
                <ErrorText error={withdraw.error} />
                {confirmWithdraw ? (
                  <>
                    <Notice tone="warning" text={t.withdrawConfirm} />
                    <ButtonRow>
                      <View style={{ flex: 1 }}><Button title={tx.common.cancel} onPress={() => setConfirmWithdraw(false)} /></View>
                      <View style={{ flex: 1 }}><Button title={t.withdraw} variant="danger" onPress={() => withdraw.mutate()} loading={withdraw.isPending} testID="face-withdraw-confirm" /></View>
                    </ButtonRow>
                  </>
                ) : (
                  <Button title={t.withdraw} icon="close-circle" variant="danger" onPress={() => setConfirmWithdraw(true)} testID="face-withdraw" />
                )}
              </Card>
            </>
          )}
        </>
      )}
      <FaceCapture
        visible={challenge !== null}
        steps={steps}
        onCancel={() => setChallenge(null)}
        onDone={(photos) => {
          const nonce = challenge!.nonce;
          setChallenge(null);
          enroll.mutate({ nonce, photos });
        }}
      />
    </Screen>
  );
}

const styles = themedStyles(() => ({
  row: { flexDirection: 'row', alignItems: 'center', justifyContent: 'space-between', gap: 8 },
  label: { fontSize: 15, fontWeight: '600', color: colors.text },
  bullet: { fontSize: 14.5, color: colors.text, lineHeight: 21 },
}));
