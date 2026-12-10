import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useEffect, useRef, useState } from 'react';
import { KeyboardAvoidingView, Platform, ScrollView, Text, TextInput, View, type ScrollViewInstance } from 'react-native';
import { api, unwrap } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { Button, Chip, colors, Loading, Muted, Notice } from '@/components/ui';
import { tx } from '@/i18n';
import { conversationToSend, type ChatMessage } from '@/lib/assistant';
import { themedStyles } from '@/lib/theme';

/**
 * Trợ lý AI (chốt 2026-12-10, ADR-0017): khung chat gọi /api/v1/Assistant/Chat; máy chủ dùng Claude với công cụ CHỈ ĐỌC chạy bằng quyền người hỏi.
 * Nội dung trò chuyện chỉ giữ trong bộ nhớ màn hình (không lưu máy chủ, không lưu máy).
 */
export default function AssistantScreen() {
  const queryClient = useQueryClient();
  const [draft, setDraft] = useState('');
  const [history, setHistory] = useState<ChatMessage[]>([]);
  const scroll = useRef<ScrollViewInstance>(null);

  const status = useQuery({ queryKey: ['assistantStatus'], queryFn: () => unwrap(api.GET('/api/v1/Assistant/Status')), retry: false, staleTime: 60_000 });

  const ask = useMutation({
    mutationFn: (messages: { role: string; content: string }[]) => unwrap(api.POST('/api/v1/Assistant/Chat', { body: { messages } })),
    onSuccess: (answer) => {
      setHistory((h) => [...h, { role: 'assistant', content: answer.reply, tools: [...(answer.toolsUsed ?? [])] }]);
      queryClient.setQueryData(['assistantStatus'], (s: typeof status.data) => (s ? { ...s, usedToday: answer.usedToday, dailyLimit: answer.dailyLimit } : s));
    },
    onError: (error) => setHistory((h) => [...h, { role: 'assistant', content: errorMessage(error), error: true }]),
  });

  useEffect(() => {
    scroll.current?.scrollToEnd?.({ animated: true });
  }, [history, ask.isPending]);

  if (status.isLoading) return <Loading />;
  if (!status.data?.enabled) return <View style={styles.pad}><Notice tone="warning" text={tx.assistant.disabled} /></View>;

  const send = (text: string) => {
    const question = text.trim();
    if (!question || ask.isPending) return;
    const next: ChatMessage[] = [...history, { role: 'user', content: question }];
    setHistory(next);
    setDraft('');
    ask.mutate(conversationToSend(next));
  };

  const bubble = (m: ChatMessage, i: number) => {
    const mine = m.role === 'user';
    return (
      <View key={i} style={[styles.row, mine ? styles.right : styles.left]}>
        <View style={[styles.bubble, mine ? styles.mine : m.error ? styles.error : styles.bot]} testID={mine ? undefined : 'assistant-reply'}>
          <Text selectable style={[styles.text, mine && styles.mineText]}>{m.content}</Text>
          {!mine && m.tools && m.tools.length > 0 && (
            <Text style={styles.tools}>{tx.assistant.looked([...new Set(m.tools)].map((t) => tx.assistant.tools[t] ?? t).join(', '))}</Text>
          )}
        </View>
      </View>
    );
  };

  return (
    <KeyboardAvoidingView behavior={Platform.OS === 'ios' ? 'padding' : undefined} style={styles.flex} keyboardVerticalOffset={90}>
      <ScrollView ref={scroll} contentContainerStyle={styles.pad} keyboardShouldPersistTaps="handled">
        {history.length === 0 && (
          <>
            {bubble({ role: 'assistant', content: tx.assistant.welcome }, -1)}
            <View style={styles.chips}>
              {Object.values(tx.assistant.suggestions).map((s, i) => <Chip key={s} label={s} onPress={() => send(s)} testID={`assistant-suggestion-${i}`} />)}
            </View>
          </>
        )}
        {history.map(bubble)}
        {ask.isPending && <Muted>{tx.assistant.thinking}</Muted>}
      </ScrollView>
      <View style={styles.composer}>
        <Muted>{tx.assistant.privacy}</Muted>
        <View style={styles.inputRow}>
          <TextInput
            value={draft}
            onChangeText={setDraft}
            placeholder={tx.assistant.placeholder}
            placeholderTextColor={colors.faint}
            accessibilityLabel={tx.assistant.placeholder}
            multiline
            maxLength={4000}
            style={styles.input}
            testID="assistant-input"
          />
          <Button title={tx.assistant.send} variant="primary" onPress={() => send(draft)} disabled={!draft.trim()} loading={ask.isPending} small testID="assistant-send" />
        </View>
        <View style={styles.footer}>
          <Muted>{tx.assistant.remaining(status.data.usedToday, status.data.dailyLimit)}</Muted>
          {history.length > 0 && <Chip label={tx.assistant.newChat} onPress={() => setHistory([])} testID="assistant-new" />}
        </View>
      </View>
    </KeyboardAvoidingView>
  );
}

const styles = themedStyles(() => ({
  flex: { flex: 1, backgroundColor: colors.background },
  pad: { padding: 16, gap: 4 },
  row: { flexDirection: 'row', marginBottom: 10 },
  left: { justifyContent: 'flex-start' },
  right: { justifyContent: 'flex-end' },
  bubble: { maxWidth: '88%', paddingVertical: 8, paddingHorizontal: 12, borderRadius: 14 },
  mine: { backgroundColor: colors.primary, borderTopRightRadius: 4 },
  bot: { backgroundColor: colors.card, borderTopLeftRadius: 4, borderWidth: 1, borderColor: colors.border },
  error: { backgroundColor: colors.dangerSoft, borderTopLeftRadius: 4, borderWidth: 1, borderColor: colors.dangerBorder },
  text: { color: colors.text, fontSize: 15, lineHeight: 21 },
  mineText: { color: '#FFFFFF' },
  tools: { color: colors.muted, fontSize: 12, marginTop: 6 },
  chips: { flexDirection: 'row', flexWrap: 'wrap', gap: 8, marginBottom: 8 },
  composer: { borderTopWidth: 1, borderTopColor: colors.border, padding: 12, gap: 8, backgroundColor: colors.card },
  inputRow: { flexDirection: 'row', alignItems: 'flex-end', gap: 8 },
  input: { flex: 1, minHeight: 40, maxHeight: 120, borderWidth: 1, borderColor: colors.border, borderRadius: 10, paddingHorizontal: 10, paddingVertical: 8, color: colors.text, fontSize: 15 },
  footer: { flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center' },
}));
