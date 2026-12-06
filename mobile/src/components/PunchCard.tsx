import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useEffect, useState } from 'react';
import { Text, View } from 'react-native';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { formatDate, formatTime, todayVn, weekday } from '@/lib/dates';
import { pendingPunch, punchNow, sendPunch, type PunchResult } from '@/lib/punch';
import { tx } from '@/i18n';
import { Button, Card, colors, Muted, Notice } from './ui';
import { themedStyles } from '@/lib/theme';

type Outcome = { text: string; tone: 'success' | 'warning' | 'danger' };

/** Kết quả lượt chấm → thông điệp cho người dùng. */
export function describePunch(result: PunchResult, locationProblem: 'denied' | 'unavailable' | null): Outcome {
  const time = formatTime(result.punch.occurredAt);
  if (result.punch.status === 'Accepted') return { text: tx.punch.accepted(time, result.geofenceName ?? ''), tone: 'success' };
  const reason = tx.punch.reasons[result.punch.reviewReason ?? ''] ?? result.punch.reviewReason ?? '';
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
        onPress={() => void finish(async () => {
          const { result, reading } = await punchNow();
          return describePunch(result, reading.problem);
        })}
      />
      <Muted>{tx.punch.hint}</Muted>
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
