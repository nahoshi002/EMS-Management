import { useQuery } from '@tanstack/react-query';
import { Text, View } from 'react-native';
import { api, unwrap } from '@/api/client';
import { Card, colors, Empty, ErrorText, Loading, Muted, Screen, Tag } from '@/components/ui';
import { tx } from '@/i18n';
import { formatDateTime } from '@/lib/dates';
import { themedStyles } from '@/lib/theme';

const ACTIVE = ['Pending', 'Waiting_Confirm'];

/**
 * Các lượt ký số VNPT SmartCA của tôi (bước 4 – 2026-12-06): tệp, mã xác nhận, trạng thái; lượt đang chờ tự làm mới 5 giây (như web).
 * Lập lượt ký (chọn văn bản/báo cáo, nhập số định danh) làm trên web; người ký xác nhận trên ứng dụng SmartCA.
 */
export default function SigningScreen() {
  const list = useQuery({
    queryKey: ['mySigning'],
    queryFn: () => unwrap(api.GET('/api/v1/Signing_Request')),
    refetchInterval: (q) => (q.state.data?.some((r) => ACTIVE.includes(r.status)) ? 5000 : false),
  });
  const t = tx.signing;
  const rows = list.data ?? [];
  return (
    <Screen onRefresh={() => void list.refetch()} refreshing={list.isRefetching}>
      <Muted>{t.hint}</Muted>
      {list.isLoading && <Loading />}
      <ErrorText error={list.error} />
      {!list.isLoading && rows.length === 0 && <Card><Empty text={t.none} icon="finger-print-outline" /></Card>}
      {rows.map((r) => (
        <Card key={r.id}>
          <View style={styles.head}>
            <Text style={styles.title} numberOfLines={2}>{r.fileName}</Text>
            <Tag text={t.statuses[r.status] ?? r.status} tone={r.status === 'Signed' ? 'success' : ACTIVE.includes(r.status) ? 'warning' : r.status === 'Failed' ? 'danger' : 'default'} />
          </View>
          <Muted>{formatDateTime(r.createdAt)}</Muted>
          {ACTIVE.includes(r.status) && <Text style={styles.code}>{t.code(r.displayCode)}</Text>}
          {r.error ? <Text style={styles.error}>{r.error}</Text> : null}
        </Card>
      ))}
    </Screen>
  );
}

const styles = themedStyles(() => ({
  head: { flexDirection: 'row', alignItems: 'center', gap: 10 },
  title: { flex: 1, fontSize: 15, fontWeight: '600', color: colors.text },
  code: { fontSize: 16, fontWeight: '700', color: colors.primary },
  error: { fontSize: 13, color: colors.danger },
}));
