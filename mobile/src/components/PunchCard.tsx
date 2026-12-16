import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useEffect, useState } from 'react';
import { Text, View } from 'react-native';
import { api, unwrap } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { formatDate, formatTime, todayVn, weekday } from '@/lib/dates';
import * as Crypto from 'expo-crypto';
import { getFaceStatus, issueChallenge, sendFacePunch, type FaceChallenge } from '@/lib/face';
import { buildPunchRequest, deviceInfo, pendingPunch, punchNow, readLocation, sendPunch, type LocationReading, type PunchResult } from '@/lib/punch';
import { FaceCapture, frontStep, turnStep } from './FaceCapture';
import { tx } from '@/i18n';
import { Button, Card, colors, Muted, Notice } from './ui';
import { themedStyles } from '@/lib/theme';

type Outcome = { text: string; tone: 'success' | 'warning' | 'danger' };

/** Kết quả lượt chấm → thông điệp cho người dùng. */
export function describePunch(result: PunchResult, locationProblem: 'denied' | 'unavailable' | null): Outcome {
  const time = formatTime(result.punch.occurredAt);
  if (result.punch.status === 'Accepted') return { text: tx.punch.accepted(time, result.geofenceName ?? ''), tone: 'success' };
  // Nhiều lý do ghép bằng dấu phẩy (vd ngoài vùng + không khớp mặt – 2026-12-06).
  const reason = (result.punch.reviewReason ?? '').split(',').filter(Boolean).map((r) => tx.punch.reasons[r] ?? r).join(', ');
  const prefix = locationProblem === 'denied' ? `${tx.punch.locationDenied} ` : locationProblem === 'unavailable' ? `${tx.punch.locationUnavailable} ` : '';
  return { text: `${prefix}${tx.punch.pending(time, reason)}`, tone: 'warning' };
}

/** Đồng hồ giờ Việt Nam, cập nhật mỗi 15 giây. */
function useClock() {
  const [now, setNow] = useState(() => new Date());
  useEffect(() => {
    const t = setInterval(() => setNow(new Date()), 15_000);
    return () => clearInterval(t);
  }, []);
  return formatTime(now.toISOString());
}

/** Nút chấm công một chạm (KT-05): lấy vị trí GPS, gửi lượt, báo kết quả; lượt mất mạng được giữ để gửi lại cùng mã. */
export function PunchCard() {
  const { can } = useAuth();
  const queryClient = useQueryClient();
  const [busy, setBusy] = useState(false);
  const [outcome, setOutcome] = useState<Outcome | null>(null);
  const pending = useQuery({ queryKey: ['pendingPunch'], queryFn: pendingPunch });
  // Chấm công khuôn mặt (2026-12-06): khi bật, mỗi lượt kèm ảnh camera trước (Android/iOS); trạng thái lấy lại khi mở app/kéo làm mới.
  const face = useQuery({ queryKey: ['faceStatus'], queryFn: getFaceStatus, enabled: can(P.mobilePunch.use), retry: false });
  const [capture, setCapture] = useState<{ reading: LocationReading; challenge: FaceChallenge | null } | null>(null);
  const clock = useClock();
  const today = todayVn();

  if (!can(P.mobilePunch.use)) {
    return <Card title={tx.punch.title} icon="finger-print"><Notice tone="primary" text={tx.punch.noPermission} /></Card>;
  }

  const finish = async (run: () => Promise<Outcome>) => {
    setBusy(true);
    try {
      setOutcome(await run());
      await queryClient.invalidateQueries({ queryKey: ['myPunches'] });
    } catch (error) {
      setOutcome(error instanceof TypeError ? { text: tx.punch.offlineSaved, tone: 'danger' } : { text: errorMessage(error), tone: 'danger' });
    } finally {
      setBusy(false);
      await queryClient.invalidateQueries({ queryKey: ['pendingPunch'] });
    }
  };

  const faceOn = face.data?.enabled === true;
  // Ngoài vùng bị chặn hay chờ duyệt theo cấu hình (2026-12-11, mặc định chặn) – dùng chung truy vấn với thẻ bản đồ.
  const mapConfig = useQuery({ queryKey: ['mapConfig'], queryFn: () => unwrap(api.GET('/api/v1/Map_Config')), staleTime: 10 * 60_000 });
  const allowOutside = mapConfig.data?.allowOutsideZone === true;
  /** Bật khuôn mặt: lấy vị trí + mã thử thách song song rồi mở camera; tắt: chấm GPS như cũ. */
  const startPunch = async () => {
    if (!faceOn) {
      await finish(async () => {
        const { result, reading } = await punchNow();
        return describePunch(result, reading.problem);
      });
      return;
    }
    setBusy(true);
    setOutcome(null);
    try {
      const [reading, challenge] = await Promise.all([readLocation(), face.data!.requireChallenge ? issueChallenge('Punch') : Promise.resolve(null)]);
      setCapture({ reading, challenge });
    } catch (error) {
      setOutcome({ text: error instanceof TypeError ? tx.face.faceOffline : errorMessage(error), tone: 'danger' });
    } finally {
      setBusy(false);
    }
  };

  return (
    <Card>
      <View style={styles.clockWrap}>
        <Text style={styles.clock} accessibilityLabel={tx.punch.clockLabel(clock)}>{clock}</Text>
        <Text style={styles.day}>{`${weekday(today)}, ${formatDate(today)}`}</Text>
      </View>
      <Button
        testID="punch-button"
        big
        icon="finger-print"
        variant="primary"
        title={busy ? tx.punch.working : tx.punch.button}
        loading={busy}
        onPress={() => void startPunch()}
      />
      <Muted>{allowOutside ? tx.punch.hint : tx.punch.hintBlocked}</Muted>
      {faceOn && <Notice tone="primary" text={tx.face.punchNeedsFace} />}
      {faceOn && !face.data?.hasActiveProfile && <Notice tone="warning" text={tx.face.notEnrolledWarn} />}
      <FaceCapture
        visible={capture !== null}
        steps={capture?.challenge ? [frontStep(), turnStep(capture.challenge.direction)] : [frontStep()]}
        onCancel={() => setCapture(null)}
        onDone={(photos) => {
          const { reading, challenge } = capture!;
          setCapture(null);
          void finish(async () => {
            const request = buildPunchRequest(reading, Crypto.randomUUID(), new Date(), deviceInfo());
            try {
              return describePunch(await sendFacePunch(request, challenge?.nonce ?? null, photos[0], photos[1] ?? null), reading.problem);
            } catch (error) {
              if (error instanceof TypeError) return { text: tx.face.faceOffline, tone: 'danger' };
              throw error;
            }
          });
        }}
      />
      {pending.data && (
        <>
          <Notice tone="warning" text={tx.punch.pendingResend} />
          <Button title={tx.punch.resend} icon="refresh" onPress={() => void finish(async () => describePunch(await sendPunch(pending.data!), null))} disabled={busy} />
        </>
      )}
      <Notice text={outcome?.text ?? null} tone={outcome?.tone ?? 'success'} />
    </Card>
  );
}

const styles = themedStyles(() => ({
  clockWrap: { alignItems: 'center', paddingVertical: 4 },
  clock: { fontSize: 44, fontWeight: '800', color: colors.navy, letterSpacing: 1 },
  day: { fontSize: 14, color: colors.muted, textTransform: 'capitalize' },
}));
