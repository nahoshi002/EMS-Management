import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { Pressable, Text, View } from 'react-native';
import Ionicons from '@expo/vector-icons/Ionicons';
import { api, unwrap, type Schemas } from '@/api/client';
import { Card, colors, Empty, ErrorText, InfoLine, Loading, Screen, Tag, SearchBox, Muted, ShowMore } from '@/components/ui';
import { tx, locale } from '@/i18n';
import { useSearchList, usePullRefresh } from '@/lib/listSearch';
import { themedStyles } from '@/lib/theme';

const money = (v: number) => tx.misc.money(Math.round(v).toLocaleString(locale()));
type Slip = Schemas['PayslipDto'];

/** Phiếu lương của tôi (FR-PAY-006, GET /Payslip/Mine – chỉ kỳ đã được phép xem): thực lĩnh nổi bật, mở rộng để xem từng khoản. */
export default function PayslipsScreen() {
  const slips = useQuery({ queryKey: ['payslips'], queryFn: () => unwrap(api.GET('/api/v1/Payslip/Mine')) });
  const pull = usePullRefresh(slips.refetch);
  const list = useSearchList(slips.data);
  return (
    <Screen {...pull}>
      {slips.isLoading && <Loading />}
      <ErrorText error={slips.error} />
      {slips.data?.length === 0 && <Card><Empty text={tx.me.noPayslips} icon="wallet-outline" /></Card>}
      {list.all > 0 && <SearchBox testID="payslip-search" value={list.search} onChangeText={list.setSearch} count={{ shown: list.total, total: list.all }} />}
      {list.all > 0 && list.total === 0 && <Muted>{tx.common.noMatch}</Muted>}
      {list.visible.map((s, i) => <SlipCard key={s.line.id} slip={s} initiallyOpen={i === 0} />)}
      <ShowMore remaining={list.remaining} onPress={list.more} />
    </Screen>
  );
}

function SlipCard({ slip: s, initiallyOpen }: { slip: Slip; initiallyOpen: boolean }) {
  const [open, setOpen] = useState(initiallyOpen);
  const earnings = s.line.components.filter((c) => c.kind === 'Earning');
  const deductions = s.line.components.filter((c) => c.kind !== 'Earning');
  return (
    <Card title={tx.payslip.period(s.periodCode)} icon="wallet" right={<Tag text={tx.payslip.statuses[s.periodStatus] ?? s.periodStatus} tone={s.periodStatus === 'Paid' || s.periodStatus === 'Closed' ? 'success' : 'primary'} />}>
      <View style={styles.net}>
        <Text style={styles.netLabel}>{tx.me.net}</Text>
        <Text style={styles.netValue}>{money(s.line.netAmount)}</Text>
      </View>
      <View style={styles.split}>
        <View style={styles.splitCell}>
          <Text style={styles.splitLabel}>{tx.me.gross}</Text>
          <Text style={[styles.splitValue, { color: colors.success }]}>{money(s.line.grossAmount)}</Text>
        </View>
        <View style={styles.splitCell}>
          <Text style={styles.splitLabel}>{tx.me.deduction}</Text>
          <Text style={[styles.splitValue, { color: colors.danger }]}>{money(s.line.deductionAmount)}</Text>
        </View>
      </View>
      <InfoLine label={tx.payslip.paidDays} value={s.line.paidDays.toLocaleString(locale())} />
      {s.line.overtimeMinutes > 0 && <InfoLine label={tx.payslip.overtime} value={tx.payslip.hours(s.line.overtimeMinutes / 60)} />}
      <Pressable accessibilityRole="button" onPress={() => setOpen(!open)} style={styles.toggle}>
        <Text style={styles.toggleText}>{open ? tx.payslip.hideDetail : tx.payslip.showDetail}</Text>
        <Ionicons name={open ? 'chevron-up' : 'chevron-down'} size={16} color={colors.primary} />
      </Pressable>
      {open && (
        <View style={{ gap: 4 }}>
          {s.line.baseSalary > 0 && <InfoLine label={tx.payslip.baseSalary} value={money(s.line.baseSalary)} />}
          {earnings.length > 0 && <Text style={styles.group}>{tx.payslip.earnings}</Text>}
          {earnings.map((c, i) => <InfoLine key={`e-${c.code}-${i}`} label={tx.payslip.component(c.code)} value={money(c.amount)} />)}
          {deductions.length > 0 && <Text style={styles.group}>{tx.payslip.deductions}</Text>}
          {deductions.map((c, i) => <InfoLine key={`d-${c.code}-${i}`} label={tx.payslip.component(c.code)} value={`− ${money(c.amount)}`} />)}
        </View>
      )}
    </Card>
  );
}

const styles = themedStyles(() => ({
  net: { backgroundColor: colors.primarySoft, borderRadius: 12, padding: 14, alignItems: 'center' },
  netLabel: { fontSize: 13, color: colors.primary, fontWeight: '600' },
  netValue: { fontSize: 28, fontWeight: '800', color: colors.navy, marginTop: 2 },
  split: { flexDirection: 'row', gap: 10 },
  splitCell: { flex: 1, backgroundColor: colors.subtle, borderRadius: 10, padding: 10 },
  splitLabel: { fontSize: 12, color: colors.muted },
  splitValue: { fontSize: 16, fontWeight: '700', marginTop: 2 },
  toggle: { flexDirection: 'row', alignItems: 'center', justifyContent: 'center', gap: 4, paddingVertical: 6 },
  toggleText: { color: colors.primary, fontWeight: '600', fontSize: 14 },
  group: { fontSize: 12, fontWeight: '700', color: colors.muted, textTransform: 'uppercase', marginTop: 8 },
}));
