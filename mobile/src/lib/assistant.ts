/** Trợ lý AI (2026-12-10): tin nhắn trên máy và cách cắt lịch sử trước khi gửi (khớp AssistantSettings.MaxMessages của máy chủ). */
export type ChatMessage = { role: 'user' | 'assistant'; content: string; tools?: string[]; error?: boolean };

export const MAX_MESSAGES = 20;

/** Gửi tối đa 20 tin gần nhất, bỏ tin lỗi (và câu hỏi không có trả lời), bắt đầu bằng câu hỏi – máy chủ yêu cầu xen kẽ người dùng / trợ lý. */
export function conversationToSend(history: ChatMessage[]): { role: string; content: string }[] {
  const clean: ChatMessage[] = [];
  for (const m of history) {
    if (m.error) {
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
