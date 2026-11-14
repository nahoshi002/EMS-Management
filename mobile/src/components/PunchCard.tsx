import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { formatTime } from '@/lib/dates';
import { pendingPunch, punchNow, sendPunch, type PunchResult } from '@/lib/punch';
import { vi } from '@/i18n/vi';
import { Button, Card, Muted, Notice } from './ui';

type Outcome = { text: string; tone: 'success' | 'warning' | 'danger' };

/** Kết quả lượt chấm → thông điệp cho người dùng. */
export function describePunch(result: PunchResult, locationProblem: 'denied' | 'unavailable' | null): Outcome {
  const time = formatTime(result.punch.occurredAt);
  if (result.punch.status === 'Accepted') return { text: vi.punch.accepted(time, result.geofenceName ?? ''), tone: 'success' };
  const reason = vi.punch.reasons[result.punch.reviewReason ?? ''] ?? result.punch.reviewReason ?? '';
  const prefix = locationProblem === 'denied' ? `${vi.punch.locationDenied} ` : locationProblem === 'unavailable' ? `${vi.punch.locationUnavailable} ` : '';
  return { text: `${prefix}${vi.punch.pending(time, reason)}`, tone: 'warning' };
}

/** Nút chấm công một chạm (KT-05): lấy vị trí GPS, gửi lượt, báo kết quả; lượt mất mạng được giữ để gửi lại cùng mã. */
export function PunchCard() {
  const { can } = useAuth();
  const queryClient = useQueryClient();
  const [busy, setBusy] = useState(false);
  const [outcome, setOutcome] = useState<Outcome | null>(null);
  const pending = useQuery({ queryKey: ['pendingPunch'], queryFn: pendingPunch });

  if (!can(P.mobilePunch.use)) {
    return <Card title={vi.punch.title}><Muted>{vi.punch.noPermission}</Muted></Card>;
  }

  const finish = async (run: () => Promise<Outcome>) => {
    setBusy(true);
    try {
      setOutcome(await run());
      await queryClient.invalidateQueries({ queryKey: ['myPunches'] });
    } catch (error) {
      setOutcome(error instanceof TypeError ? { text: vi.punch.offlineSaved, tone: 'danger' } : { text: errorMessage(error), tone: 'danger' });
    } finally {
      setBusy(false);
      await queryClient.invalidateQueries({ queryKey: ['pendingPunch'] });
    }
  };

  return (
    <Card title={vi.punch.title}>
      <Muted>{vi.punch.hint}</Muted>
      <Button
        testID="punch-button"
        big
        variant="primary"
        title={busy ? vi.punch.working : vi.punch.button}
        loading={busy}
        onPress={() => void finish(async () => {
          const { result, reading } = await punchNow();
          return describePunch(result, reading.problem);
        })}
      />
      {pending.data && (
        <>
          <Notice tone="warning" text={vi.punch.pendingResend} />
          <Button title={vi.punch.resend} onPress={() => void finish(async () => describePunch(await sendPunch(pending.data!), null))} disabled={busy} />
        </>
      )}
      <Notice text={outcome?.text ?? null} tone={outcome?.tone ?? 'success'} />
    </Card>
  );
}
