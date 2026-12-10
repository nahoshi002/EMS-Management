import { CopyOutlined, PlusOutlined, RobotOutlined, SendOutlined } from '@ant-design/icons';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Alert, Button, Drawer, FloatButton, Input, Space, Tag, Tooltip, Typography, theme } from 'antd';
import { Fragment, useEffect, useRef, useState, type KeyboardEvent, type ReactNode } from 'react';
import { Link } from 'react-router-dom';
import { api, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { tx } from '@/i18n';

/**
 * Trợ lý AI (chốt 2026-12-10, ADR-0017): nút nổi góc phải → ngăn chat. Máy chủ gọi Claude với công cụ CHỈ ĐỌC chạy bằng quyền người hỏi; không lưu nội dung
 * trò chuyện (giữ trong sessionStorage của tab). Nút chỉ hiện khi máy chủ báo trợ lý bật cho tài khoản này (nhân viên, đã có khóa API).
 */

type Message = { role: 'user' | 'assistant'; content: string; tools?: string[]; error?: boolean };
type Status = Schemas['AssistantStatusDto'];

const STORAGE_KEY = 'ems.assistant.chat';
/** Khớp giới hạn máy chủ (AssistantSettings.MaxMessages). */
const MAX_MESSAGES = 20;

function loadHistory(): Message[] {
  try {
    const raw = sessionStorage.getItem(STORAGE_KEY);
    return raw ? (JSON.parse(raw) as Message[]) : [];
  } catch {
    return [];
  }
}

/** Gửi tối đa 20 tin gần nhất, bỏ tin lỗi, bắt đầu bằng câu hỏi (máy chủ yêu cầu xen kẽ người dùng / trợ lý). */
export function conversationToSend(history: Message[]): { role: string; content: string }[] {
  const clean: Message[] = [];
  for (const m of history) {
    if (m.error) {
      // Câu hỏi không có trả lời (lỗi) → bỏ cả câu hỏi đó để giữ xen kẽ.
      if (clean.at(-1)?.role === 'user') clean.pop();
      continue;
    }
    if (clean.at(-1)?.role === m.role) clean.pop();
    clean.push(m);
  }
  let tail = clean.slice(-MAX_MESSAGES);
  while (tail.length > 0 && tail[0].role !== 'user') tail = tail.slice(1);
  return tail.map(({ role, content }) => ({ role, content }));
}

/** Đường dẫn web trong câu trả lời ("/approvals", "/time/leaves?…") → liên kết trong app; phần còn lại giữ nguyên chữ. */
export function linkify(text: string): ReactNode[] {
  const parts: ReactNode[] = [];
  const pattern = /(^|[\s(])(\/[a-z][\w\-/]*(?:\?[\w=&\-%.]*)?)/gi;
  let last = 0;
  for (const match of text.matchAll(pattern)) {
    const start = (match.index ?? 0) + match[1].length;
    const path = match[2].replace(/[.,;:]+$/, '');
    parts.push(text.slice(last, start));
    parts.push(<Link key={start} to={path}>{path}</Link>);
    last = start + path.length;
  }
  parts.push(text.slice(last));
  return parts;
}

export function AssistantChat() {
  const { token } = theme.useToken();
  const queryClient = useQueryClient();
  const [open, setOpen] = useState(false);
  const [draft, setDraft] = useState('');
  const [history, setHistory] = useState<Message[]>(loadHistory);
  const listRef = useRef<HTMLDivElement>(null);

  const status = useQuery({
    queryKey: ['assistant-status'],
    queryFn: () => unwrap(api.GET('/api/v1/Assistant/Status')) as Promise<Status>,
    staleTime: 60_000,
  });

  useEffect(() => {
    sessionStorage.setItem(STORAGE_KEY, JSON.stringify(history));
    const list = listRef.current;
    if (typeof list?.scrollTo === 'function') list.scrollTo({ top: list.scrollHeight, behavior: 'smooth' });
  }, [history]);

  const ask = useMutation({
    mutationFn: (messages: { role: string; content: string }[]) =>
      unwrap(api.POST('/api/v1/Assistant/Chat', { body: { messages } })),
    onSuccess: (answer) => {
      setHistory((h) => [...h, { role: 'assistant', content: answer.reply, tools: [...(answer.toolsUsed ?? [])] }]);
      queryClient.setQueryData<Status>(['assistant-status'], (s) => (s ? { ...s, usedToday: answer.usedToday, dailyLimit: answer.dailyLimit } : s));
    },
    onError: (error) => setHistory((h) => [...h, { role: 'assistant', content: errorMessage(error), error: true }]),
  });

  if (!status.data?.enabled) return null;

  const send = (text: string) => {
    const question = text.trim();
    if (!question || ask.isPending) return;
    const next: Message[] = [...history, { role: 'user', content: question }];
    setHistory(next);
    setDraft('');
    ask.mutate(conversationToSend(next));
  };

  const onKeyDown = (e: KeyboardEvent<HTMLTextAreaElement>) => {
    if (e.key === 'Enter' && !e.shiftKey && !e.nativeEvent.isComposing) {
      e.preventDefault();
      send(draft);
    }
  };

  const bubble = (m: Message, i: number) => {
    const mine = m.role === 'user';
    return (
      <div key={i} style={{ display: 'flex', justifyContent: mine ? 'flex-end' : 'flex-start', marginBottom: 12 }}>
        <div
          className="ems-assistant-bubble"
          style={{
            maxWidth: '88%',
            padding: '8px 12px',
            borderRadius: 12,
            whiteSpace: 'pre-wrap',
            wordBreak: 'break-word',
            background: mine ? token.colorPrimary : m.error ? token.colorErrorBg : token.colorFillTertiary,
            color: mine ? token.colorTextLightSolid : token.colorText,
            borderTopRightRadius: mine ? 4 : 12,
            borderTopLeftRadius: mine ? 12 : 4,
          }}
        >
          {mine ? m.content : linkify(m.content)}
          {!mine && !m.error && i >= 0 && (
            <div style={{ marginTop: 6, display: 'flex', gap: 4, alignItems: 'center', flexWrap: 'wrap' }}>
              {m.tools && m.tools.length > 0 && (
                <Typography.Text type="secondary" style={{ fontSize: 12 }}>
                  {tx.assistant.looked([...new Set(m.tools)].map((t) => tx.assistant.tools[t] ?? t).join(', '))}
                </Typography.Text>
              )}
              <Tooltip title={tx.assistant.copy}>
                <Button size="small" type="text" icon={<CopyOutlined />} aria-label={tx.assistant.copy}
                  onClick={() => void navigator.clipboard?.writeText(m.content)} />
              </Tooltip>
            </div>
          )}
        </div>
      </div>
    );
  };

  return (
    <>
      <FloatButton
        type="primary"
        icon={<RobotOutlined />}
        tooltip={tx.assistant.open}
        aria-label={tx.assistant.open}
        onClick={() => setOpen(true)}
        style={{ insetInlineEnd: 28, insetBlockEnd: 28 }}
        data-testid="assistant-open"
      />
      <Drawer
        open={open}
        onClose={() => setOpen(false)}
        width={440}
        title={
          <div>
            <div>{tx.assistant.title}</div>
            <Typography.Text type="secondary" style={{ fontSize: 12, fontWeight: 400 }}>{tx.assistant.subtitle}</Typography.Text>
          </div>
        }
        extra={
          <Button icon={<PlusOutlined />} onClick={() => setHistory([])} disabled={history.length === 0 || ask.isPending}>
            {tx.assistant.newChat}
          </Button>
        }
        styles={{ body: { display: 'flex', flexDirection: 'column', padding: 0 } }}
      >
        <div ref={listRef} style={{ flex: '1 1 auto', overflowY: 'auto', padding: 16 }} data-testid="assistant-messages">
          {history.length === 0 && (
            <Fragment>
              {bubble({ role: 'assistant', content: tx.assistant.welcome }, -1)}
              <Space wrap style={{ marginBottom: 8 }}>
                {Object.values(tx.assistant.suggestions).map((s) => (
                  <Tag key={s} style={{ cursor: 'pointer', padding: '4px 8px' }} onClick={() => send(s)}>{s}</Tag>
                ))}
              </Space>
            </Fragment>
          )}
          {history.map(bubble)}
          {ask.isPending && (
            <Typography.Text type="secondary" style={{ display: 'block' }} data-testid="assistant-thinking">{tx.assistant.thinking}</Typography.Text>
          )}
        </div>
        <div style={{ borderTop: `1px solid ${token.colorBorderSecondary}`, padding: 12 }}>
          <Alert type="info" showIcon={false} style={{ fontSize: 12, padding: '4px 8px', marginBottom: 8 }} message={tx.assistant.privacy} />
          <div style={{ display: 'flex', gap: 8 }}>
            <Input.TextArea
              value={draft}
              onChange={(e) => setDraft(e.target.value)}
              onKeyDown={onKeyDown}
              placeholder={tx.assistant.placeholder}
              autoSize={{ minRows: 1, maxRows: 5 }}
              maxLength={4000}
              aria-label={tx.assistant.placeholder}
              data-testid="assistant-input"
            />
            <Button type="primary" icon={<SendOutlined />} onClick={() => send(draft)} loading={ask.isPending} disabled={!draft.trim()}
              aria-label={tx.assistant.send} data-testid="assistant-send" />
          </div>
          <Typography.Text type="secondary" style={{ fontSize: 12, display: 'block', marginTop: 6 }}>
            {tx.assistant.remaining(status.data.usedToday, status.data.dailyLimit)}
          </Typography.Text>
        </div>
      </Drawer>
    </>
  );
}
