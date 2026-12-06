import { useQuery } from '@tanstack/react-query';
import { router } from 'expo-router';
import { Text, View } from 'react-native';
import { api, unwrap } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { Button, Card, colors, Empty, ErrorText, Loading, Muted, Screen, Tag } from '@/components/ui';
import { tx } from '@/i18n';
import { formatDate, formatDateTime } from '@/lib/dates';
import { themedStyles } from '@/lib/theme';

/**
 * Yêu cầu bảo trì đang mở (FR-AST-004/005, bước 4 – 2026-12-06) trên các thiết bị tài khoản xem được: loại, hạn, quá hạn, trạng thái.
 * Báo hỏng ở màn Thiết bị (đã có); xử lý/hoàn tất phiếu làm trên web.
 */
export default function MaintenanceScreen() {
  const { can } = useAuth();
  const list = useQuery({
    queryKey: ['maintenance', 'open'],
    queryFn: () => unwrap(api.GET('/api/v1/Maintenance_Request', { params: { query: { Open_Only: true, Page_Size: 50 } } })),
    enabled: can(P.equipment.read),
  });
  const t = tx.maintenance;
  const items = list.data?.items ?? [];
  return (
    <Screen onRefresh={() => void list.refetch()} refreshing={list.isRefetching}>
      <Muted>{t.hint}</Muted>
      {can(P.maintenance.create) && <Button icon="construct" title={t.openEquipment} onPress={() => router.push('/equipment')} />}
      {list.isLoading && <Loading />}
      <ErrorText error={list.error} />
      {!list.isLoading && items.length === 0 && <Card><Empty text={t.none} icon="construct-outline" /></Card>}
      {items.map((m) => (
        <Card key={m.request.id}>
          <View style={styles.head}>
            <View style={{ flex: 1 }}>
              <Text style={styles.title}>{`${m.equipmentCode} · ${m.equipmentName}`}</Text>
              <Text style={styles.sub}>{`${t.types[m.request.type] ?? m.request.type} · ${formatDateTime(m.request.createdAt)}`}</Text>
            </View>
            <Tag text={t.statuses[m.request.status] ?? m.request.status} tone={m.request.status === 'In_Progress' ? 'primary' : 'warning'} />
          </View>
          {m.overdue ? <Tag text={t.overdue} tone="danger" icon="alarm" /> : m.request.dueDate ? <Muted>{t.due(formatDate(m.request.dueDate))}</Muted> : null}
        </Card>
      ))}
    </Screen>
  );
}

const styles = themedStyles(() => ({
  head: { flexDirection: 'row', alignItems: 'center', gap: 10 },
  title: { fontSize: 15, fontWeight: '700', color: colors.text },
  sub: { fontSize: 13, color: colors.muted, marginTop: 2 },
}));
