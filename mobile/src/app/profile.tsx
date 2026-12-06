import { useQuery } from '@tanstack/react-query';
import { StyleSheet, Text, View } from 'react-native';
import { api, unwrap } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { Card, colors, Empty, ErrorText, InfoLine, Loading, Notice, Screen, Tag, type Tone } from '@/components/ui';
import { addDays, formatDate, todayVn } from '@/lib/dates';
import { tx } from '@/i18n';
import { usePullRefresh } from '@/lib/listSearch';
import { themedStyles } from '@/lib/theme';

const SOON_DAYS = 30;

/** Hạn của giấy tờ → nhãn: đã hết hạn / sắp hết hạn trong 30 ngày (cùng mốc với ô trang chủ web) / còn hiệu lực. */
function expiry(validTo: string | null | undefined, today: string): { text: string; tone: Tone } | null {
  if (!validTo) return null;
  if (validTo < today) return { text: tx.profile.expired, tone: 'danger' };
  if (validTo <= addDays(today, SOON_DAYS)) return { text: tx.profile.expiringSoon, tone: 'warning' };
  return { text: tx.profile.valid, tone: 'success' };
}

/** Hồ sơ của tôi (FR-HR-008, GET /My_Profile – chỉ xem): thông tin nhân viên, hợp đồng, bằng cấp/chứng chỉ, thử việc. Sửa thông tin: gửi đề nghị trên web. */
export default function ProfileScreen() {
  const { me } = useAuth();
  const today = todayVn();
  const profile = useQuery({ queryKey: ['myProfile'], queryFn: () => unwrap(api.GET('/api/v1/My_Profile')), enabled: !!me?.employeeId, retry: false });
  const pull = usePullRefresh(profile.refetch);
  const p = profile.data;

  if (!me?.employeeId) return <Screen><Notice tone="primary" text={tx.me.noEmployee} /></Screen>;
  return (
    <Screen {...pull}>
      {profile.isLoading && <Loading />}
      <ErrorText error={profile.error} />
      {p && (
        <>
          <Card title={tx.profile.personal} icon="person">
            <InfoLine label={tx.me.code} value={p.employee.code} />
            <InfoLine label={tx.profile.name} value={p.employee.name} strong />
            {p.employee.birthDate ? <InfoLine label={tx.profile.birthDate} value={formatDate(p.employee.birthDate)} /> : null}
            {p.employee.hireDate ? <InfoLine label={tx.profile.hireDate} value={formatDate(p.employee.hireDate)} /> : null}
            {p.employee.phone ? <InfoLine label={tx.me.phone} value={p.employee.phone} /> : null}
            {p.employee.email ? <InfoLine label={tx.me.email} value={p.employee.email} /> : null}
            <Text style={styles.hint}>{tx.profile.editHint}</Text>
          </Card>

          <Card title={tx.profile.contracts} icon="document-text">
            {p.contracts.length === 0 && <Empty text={tx.profile.noContracts} />}
            {p.contracts.map((c) => {
              const ex = c.status === 'Active' ? expiry(c.effectiveTo, today) : null;
              return (
                <View key={c.id} style={styles.item}>
                  <View style={styles.itemHead}>
                    <Text style={styles.itemTitle}>{c.number}</Text>
                    <Tag text={tx.profile.contractStatuses[c.status] ?? c.status} tone={c.status === 'Active' ? 'success' : 'default'} />
                  </View>
                  <Text style={styles.sub}>
                    {`${c.type} · ${formatDate(c.effectiveFrom)} → ${c.effectiveTo ? formatDate(c.effectiveTo) : tx.profile.indefinite}`}
                  </Text>
                  {ex && ex.tone !== 'success' && <Tag text={ex.text} tone={ex.tone} icon="alarm" />}
                </View>
              );
            })}
          </Card>

          <Card title={tx.profile.credentials} icon="ribbon">
            {p.credentials.length === 0 && <Empty text={tx.profile.noCredentials} />}
            {p.credentials.map((c) => {
              const ex = c.noExpiry ? null : expiry(c.validTo, today);
              return (
                <View key={c.id} style={styles.item}>
                  <View style={styles.itemHead}>
                    <Text style={styles.itemTitle}>{c.number}</Text>
                    {ex ? <Tag text={ex.text} tone={ex.tone} /> : <Tag text={tx.profile.noExpiry} tone="success" />}
                  </View>
                  <Text style={styles.sub}>
                    {[c.issuer, `${formatDate(c.validFrom)} → ${c.noExpiry || !c.validTo ? tx.profile.noExpiry : formatDate(c.validTo)}`,
                      tx.profile.verification[c.verificationStatus] ?? c.verificationStatus].filter(Boolean).join(' · ')}
                  </Text>
                </View>
              );
            })}
          </Card>

          {p.probations.length > 0 && (
            <Card title={tx.profile.probations} icon="hourglass">
              {p.probations.map((x) => (
                <View key={x.id} style={styles.item}>
                  <View style={styles.itemHead}>
                    <Text style={styles.itemTitle}>{`${formatDate(x.startDate)} → ${formatDate(x.plannedEndDate)}`}</Text>
                    <Tag text={tx.profile.probationStatuses[x.status] ?? x.status} tone={x.status === 'Passed' ? 'success' : x.status === 'Failed' ? 'danger' : 'warning'} />
                  </View>
                </View>
              ))}
            </Card>
          )}
        </>
      )}
    </Screen>
  );
}

const styles = themedStyles(() => ({
  item: { gap: 4, paddingVertical: 10, borderBottomWidth: StyleSheet.hairlineWidth, borderBottomColor: colors.border },
  itemHead: { flexDirection: 'row', alignItems: 'center', justifyContent: 'space-between', gap: 8 },
  itemTitle: { fontSize: 15, fontWeight: '600', color: colors.text, flexShrink: 1 },
  sub: { fontSize: 13, color: colors.muted },
  hint: { fontSize: 12, color: colors.muted, marginTop: 4 },
}));
