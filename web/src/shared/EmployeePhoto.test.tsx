import { act, fireEvent, screen, waitFor } from '@testing-library/react';
import { StrictMode, useState } from 'react';
import { describe, expect, it } from 'vitest';
import { renderWithProviders } from '@/test/render';
import { EmployeeAvatar } from './EmployeePhoto';

// Ảnh JPEG 1×1 (chỉ cần là ảnh có nội dung) – máy chủ trả ảnh đại diện của tôi.
const JPEG = Uint8Array.from(atob('/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDAAgGBgcGBQgHBwcJCQgKDBQNDAsLDBkSEw8UHRofHh0aHBwgJC4nICIsIxwcKDcpLDAxNDQ0Hyc5PTgyPC4zNDL/wAALCAABAAEBAREA/8QAFAABAAAAAAAAAAAAAAAAAAAACf/EABQQAQAAAAAAAAAAAAAAAAAAAAD/2gAIAQEAAD8AKp//2Q=='), (c) => c.charCodeAt(0));
globalThis.fetch = (async () => new Response(JPEG, { status: 200, headers: { 'Content-Type': 'image/jpeg' } })) as unknown as typeof fetch;

/** Avatar thanh trên tải trước; khung ảnh trang Hồ sơ gắn sau, khi ảnh đã nằm trong cache (tình huống lỗi người dùng báo 2026-11-23). */
function Page() {
  const [second, setSecond] = useState(false);
  return (
    <>
      <EmployeeAvatar path="/api/v1/My_Profile/Photo" alt="dau-trang" />
      <button type="button" onClick={() => setSecond(true)}>mo-ho-so</button>
      {second && <EmployeeAvatar path="/api/v1/My_Profile/Photo" alt="ho-so" />}
    </>
  );
}

describe('ảnh đại diện (EmployeeAvatar)', () => {
  it('nơi gắn sau khi ảnh đã có trong cache vẫn hiện ảnh, kể cả StrictMode gỡ/gắn lại', async () => {
    renderWithProviders(<StrictMode><Page /></StrictMode>);
    const first = await screen.findByAltText('dau-trang');
    await waitFor(() => expect(first.getAttribute('src')).toMatch(/^data:image\/jpeg;base64,/));
    await act(async () => { fireEvent.click(screen.getByText('mo-ho-so')); });
    const second = await screen.findByAltText('ho-so');
    // Trước đây: URL blob đã bị thu hồi khi StrictMode gỡ component → ảnh hỏng. Nay cùng data URL còn dùng được.
    expect(second.getAttribute('src')).toBe(first.getAttribute('src'));
  });
});
