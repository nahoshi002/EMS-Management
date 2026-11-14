import { useQuery } from '@tanstack/react-query';
import { api, unwrap } from '@/api/client';
import { Card, Empty, ErrorText, Loading, Muted, Row, Screen } from '@/components/ui';
import { vi } from '@/i18n/vi';

const money = (v: number) => `${Math.round(v).toLocaleString('vi-VN')} đ`;

/** Phiếu lương của tôi (FR-PAY-006, GET /Payslip/Mine – chỉ kỳ đã được phép xem). */
export default function PayslipsScreen() {
  const slips = useQuery({ queryKey: ['payslips'], queryFn: () => unwrap(api.GET('/api/v1/Payslip/Mine')) });
  return (
    <Screen refreshing={slips.isFetching} onRefresh={() => void slips.refetch()}>
      {slips.isLoading && <Loading />}
      <ErrorText error={slips.error} />
      {slips.data?.length === 0 && <Empty text={vi.me.noPayslips} />}
      {slips.data?.map((s) => (
        <Card key={s.line.id} title={s.periodCode}>
          <Row title={vi.me.gross} right={<Muted>{money(s.line.grossAmount)}</Muted>} />
          <Row title={vi.me.deduction} right={<Muted>{money(s.line.deductionAmount)}</Muted>} />
          <Row title={vi.me.net} right={<Muted>{money(s.line.netAmount)}</Muted>} />
          <Row title={vi.me.paidDays(s.line.paidDays)} />
          {s.line.components.map((c, i) => (
            <Row key={`${c.code}-${i}`} title={c.code} right={<Muted>{money(c.amount)}</Muted>} />
          ))}
        </Card>
      ))}
    </Screen>
  );
}
