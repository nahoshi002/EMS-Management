import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Text, View } from 'react-native';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { Button, Card, Chip, colors, Empty, ErrorText, Field, Loading, Muted, Notice, Screen, SearchBox, Tag } from '@/components/ui';
import { tx } from '@/i18n';
import { addDays, formatDate, parseVnDate, todayVn, vnDateTime } from '@/lib/dates';
import { themedStyles } from '@/lib/theme';

type Delegation = Schemas['DelegationDto'];

const vnText = (iso: string) => `${iso.slice(8, 10)}/${iso.slice(5, 7)}/${iso.slice(0, 4)}`;

/** Khoảng hiệu lực [đầu ngày "từ", đầu ngày sau "đến") giờ Việt Nam (quy ước D16); sai → null. */
export function delegationRange(fromText: string, toText: string): { from: string; to: string } | null {
  const from = parseVnDate(fromText);
  const to = parseVnDate(toText);
  if (!from || !to || to < from) return null;
  return { from: vnDateTime(from, '00:00'), to: vnDateTime(addDays(to, 1), '00:00') };
}

/**
 * Ủy quyền duyệt (FR-IAM-006, bước 4 – 2026-12-06): xem ủy quyền của tôi (cho đi và nhận về), tạo ủy quyền cho người khác (mọi loại hồ sơ) trong khoảng
 * ngày, thu hồi trước hạn (không xóa). Máy chủ kiểm quyền IAM.Delegation.* như trên web.
 */
export default function DelegationsScreen() {
  const { me, can } = useAuth();
  const queryClient = useQueryClient();
  const userId = me?.userId ?? '';
  const [search, setSearch] = useState('');
  const [toUser, setToUser] = useState<{ userId: string; name: string } | null>(null);
  const [from, setFrom] = useState(vnText(todayVn()));
  const [to, setTo] = useState(vnText(addDays(todayVn(), 7)));
  const [problem, setProblem] = useState<string | null>(null);
  const [message, setMessage] = useState<string | null>(null);

  const list = useQuery({
    queryKey: ['delegations', userId],
    queryFn: () => unwrap(api.GET('/api/v1/Delegation', { params: { query: { User_ID: userId } } })),
    enabled: !!userId && can(P.delegation.read),
  });
  const ids = [...new Set((list.data ?? []).flatMap((d) => [d.fromUserId, d.toUserId]))];
  const names = useQuery({
    queryKey: ['personNames', ids.sort().join(',')],
    queryFn: () => unwrap(api.GET('/api/v1/Person_Name', { params: { query: { Ids: ids } } })),
    enabled: ids.length > 0,
  });
  const nameOf = (id: string) => names.data?.find((n) => n.userId === id)?.name ?? '—';
  const people = useQuery({
    queryKey: ['personSearch', search.trim()],
    queryFn: () => unwrap(api.GET('/api/v1/Person_Name/Search', { params: { query: { Search: search.trim() } } })),
    enabled: search.trim().length >= 2 && can(P.delegation.manage),
  });
  const done = async (text: string) => {
    setMessage(text);
    await queryClient.invalidateQueries({ queryKey: ['delegations'] });
  };
  const create = useMutation({
    mutationFn: (range: { from: string; to: string }) => unwrap(api.POST('/api/v1/Delegation', {
      body: { fromUserId: userId, toUserId: toUser!.userId, scopeType: 'All', effectiveFrom: range.from, effectiveTo: range.to },
    })),
    onSuccess: async () => {
      setToUser(null);
      setSearch('');
      await done(tx.delegation.created);
    },
  });
  const revoke = useMutation({
    mutationFn: (d: Delegation) => unwrap(api.POST('/api/v1/Delegation/{id}/Revoke', { params: { path: { id: d.id } }, headers: ifMatch(d.rowVersion) })),
    onSuccess: () => done(tx.delegation.revoked),
  });
  const submit = () => {
    setProblem(null);
    setMessage(null);
    const range = delegationRange(from, to);
    if (!toUser || !range || toUser.userId === userId) return setProblem(tx.delegation.invalid);
    create.mutate(range);
  };

  const t = tx.delegation;
  const rows = [...(list.data ?? [])].sort((a, b) => b.effectiveFrom.localeCompare(a.effectiveFrom));
  return (
    <Screen onRefresh={() => void list.refetch()} refreshing={list.isRefetching}>
      <Muted>{t.hint}</Muted>
      <Notice tone="success" text={message} />
      {can(P.delegation.manage) && (
        <Card title={t.new} icon="person-add">
          <SearchBox value={search} onChangeText={(v) => { setSearch(v); setToUser(null); }} placeholder={t.search} testID="delegation-search" />
          <View style={styles.chips}>
            {(people.data ?? []).filter((p) => p.userId !== userId).map((p) => (
              <Chip key={p.userId} label={p.name} selected={toUser?.userId === p.userId} onPress={() => setToUser(p)} />
            ))}
          </View>
          <Field label={t.fromDate} value={from} onChangeText={setFrom} />
          <Field label={t.toDate} value={to} onChangeText={setTo} />
          <Notice tone="danger" text={problem} />
          <ErrorText error={create.error} />
          <Button title={toUser ? `${t.create} · ${toUser.name}` : t.create} icon="checkmark" variant="primary" onPress={submit} loading={create.isPending} />
        </Card>
      )}
      <Card title={t.mine} icon="list">
        {list.isLoading && <Loading />}
        <ErrorText error={list.error ?? revoke.error} />
        {!list.isLoading && rows.length === 0 && <Empty text={t.none} />}
        {rows.map((d) => (
          <View key={d.id} style={styles.item}>
            <View style={styles.head}>
              <Text style={styles.title}>{d.fromUserId === userId ? t.to(nameOf(d.toUserId)) : t.from(nameOf(d.fromUserId))}</Text>
              <Tag text={d.isEffective ? t.statuses.Active : (t.statuses[d.status] ?? d.status)} tone={d.isEffective ? 'success' : 'default'} />
            </View>
            <Muted>{t.period(formatDate(d.effectiveFrom), formatDate(new Date(Date.parse(d.effectiveTo) - 1).toISOString()))}</Muted>
            {d.status === 'Active' && d.fromUserId === userId && can(P.delegation.manage) && (
              <Button small icon="close" title={t.revoke} variant="danger" onPress={() => revoke.mutate(d)} loading={revoke.isPending && revoke.variables === d} />
            )}
          </View>
        ))}
      </Card>
    </Screen>
  );
}

const styles = themedStyles(() => ({
  chips: { flexDirection: 'row', flexWrap: 'wrap', gap: 8 },
  item: { gap: 4, paddingVertical: 10, borderBottomWidth: 1, borderBottomColor: colors.border },
  head: { flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center', gap: 8 },
  title: { flex: 1, fontSize: 15, fontWeight: '600', color: colors.text },
}));
