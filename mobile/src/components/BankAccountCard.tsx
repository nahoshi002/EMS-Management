import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Text, View } from 'react-native';
import { tx } from '@/i18n';
import { attachAndSubmit, declareBankAccount, listBanks, maskNumber, myBankAccounts, validAccountNumber, type BankAccount } from '@/lib/bank';
import type { Photo } from '@/lib/face';
import { colors, themedStyles } from '@/lib/theme';
import { IdCardCapture } from './IdCardCapture';
import { Button, Card, Chip, Empty, ErrorText, Field, Muted, Notice, Tag } from './ui';

const statusTone = (s: string) => (s === 'Active' ? 'success' : s === 'Pending' ? 'warning' : 'default') as 'success' | 'warning' | 'default';

/**
 * Tài khoản nhận lương (bước 7 – 2026-12-06; Android và iOS): danh sách tài khoản của tôi (che số), khai tài khoản mới → chụp chứng từ có tên chủ tài khoản →
 * gửi duyệt. Tên chủ tài khoản khác họ tên chỉ cảnh báo (Nhân sự kiểm tra), không chặn.
 */
export function BankAccountCard({ canDeclare }: { canDeclare: boolean }) {
  const t = tx.bank;
  const queryClient = useQueryClient();
  const accounts = useQuery({ queryKey: ['myBankAccounts'], queryFn: myBankAccounts });
  const banks = useQuery({ queryKey: ['bank'], queryFn: listBanks });
  const [form, setForm] = useState<{ bankCode: string; number: string; holder: string } | null>(null);
  const [problem, setProblem] = useState<string | null>(null);
  const [declared, setDeclared] = useState<BankAccount | null>(null);
  const [capturing, setCapturing] = useState(false);
  const [message, setMessage] = useState<string | null>(null);

  const refresh = () => Promise.all([queryClient.invalidateQueries({ queryKey: ['myBankAccounts'] }), queryClient.invalidateQueries({ queryKey: ['myProfile'] })]);
  const declare = useMutation({
    mutationFn: (v: { bankCode: string; number: string; holder: string }) => declareBankAccount(v.bankCode, v.number, v.holder),
    onSuccess: async (account) => {
      setForm(null);
      setDeclared(account);
      await refresh();
    },
  });
  const submit = useMutation({
    mutationFn: (photo: Photo) => attachAndSubmit(declared!.changeRequestId, photo),
    onSuccess: async () => {
      setDeclared(null);
      setMessage(t.sent);
      await refresh();
    },
    onSettled: () => void refresh(), // lỗi khi trình: đề nghị còn ở nháp – hiện trong danh sách đề nghị để trình lại
  });

  const send = () => {
    setProblem(null);
    if (!form?.bankCode) return setProblem(t.chooseBank);
    if (!validAccountNumber(form.number)) return setProblem(t.numberRule);
    if (!form.holder.trim()) return setProblem(t.holderRequired);
    declare.mutate(form);
  };

  const warn = declared && (!declared.nameMatches || declared.nameCheck === 'Mismatch' || declared.nameCheck === 'Not_Found');
  return (
    <Card title={t.title} icon="card-outline">
      <Notice tone="success" text={message} />
      <ErrorText error={accounts.error} />
      {(accounts.data ?? []).length === 0 && !accounts.isLoading && <Empty text={t.none} />}
      {(accounts.data ?? []).map((a) => (
        <View key={a.id} style={styles.item}>
          <View style={styles.head}>
            <Text style={styles.bank}>{`${a.bankName} ${maskNumber(a.number)}`}</Text>
            <Tag text={t.statuses[a.status] ?? a.status} tone={statusTone(a.status)} />
          </View>
          <Muted>{a.holderName}</Muted>
        </View>
      ))}

      {declared ? (
        <View style={styles.form}>
          {warn && <Notice tone="warning" text={t.nameWarning} />}
          <Notice tone="primary" text={t.needDocument} />
          <ErrorText error={submit.error} />
          <Button title={t.shootDocument} icon="camera" variant="primary" onPress={() => setCapturing(true)} loading={submit.isPending} testID="bank-shoot" />
        </View>
      ) : form ? (
        <View style={styles.form}>
          <Text style={styles.label}>{t.bank}</Text>
          <View style={styles.chips}>
            {(banks.data ?? []).map((b) => (
              <Chip key={b.code} label={b.shortName} selected={form.bankCode === b.code} onPress={() => setForm({ ...form, bankCode: b.code })} testID={`bank-${b.code}`} />
            ))}
          </View>
          <Field label={t.number} value={form.number} onChangeText={(v) => setForm({ ...form, number: v })} keyboardType="number-pad" maxLength={19} testID="bank-number" />
          <Field label={t.holder} hint={t.holderHint} value={form.holder} onChangeText={(v) => setForm({ ...form, holder: v })} autoCapitalize="characters"
            testID="bank-holder" />
          <Notice tone="danger" text={problem} />
          <ErrorText error={declare.error} />
          <Button title={t.declare} icon="send" variant="primary" onPress={send} loading={declare.isPending} testID="bank-declare" />
          <Button title={tx.common.cancel} onPress={() => setForm(null)} />
        </View>
      ) : canDeclare ? (
        <Button title={t.add} icon="add" onPress={() => { setMessage(null); setForm({ bankCode: '', number: '', holder: '' }); }} testID="bank-add" />
      ) : null}
      <IdCardCapture visible={capturing} mode="document" onCancel={() => setCapturing(false)}
        onDocument={(photo) => { setCapturing(false); submit.mutate(photo); }} />
    </Card>
  );
}

const styles = themedStyles(() => ({
  item: { gap: 2, paddingVertical: 8, borderBottomWidth: 1, borderBottomColor: colors.border },
  head: { flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center' },
  bank: { fontSize: 15, fontWeight: '600', color: colors.text },
  form: { gap: 8, marginTop: 8 },
  label: { fontSize: 13, color: colors.muted },
  chips: { flexDirection: 'row', flexWrap: 'wrap', gap: 8 },
}));
