import { expect, test } from '@playwright/test';
import zlib from 'node:zlib';
import { collectErrors, loginAs } from './helpers';

/** Ảnh đại diện (chốt 2026-11-14): nhân viên tự tải ở Hồ sơ của tôi, hiện ngay ở trang và góc thanh tiêu đề; gỡ được. */
const employeeUser = process.env.E2E_EMPLOYEE_USER ?? 'an58450';
/** Sinh PNG RGB hợp lệ (một màu) – trình duyệt giải mã, cắt vuông, thu nhỏ rồi gửi JPEG. */
function solidPng(width: number, height: number, [r, g, b]: [number, number, number]): Buffer {
  const chunk = (type: string, data: Buffer) => {
    const head = Buffer.alloc(8);
    head.writeUInt32BE(data.length, 0);
    head.write(type, 4, 'ascii');
    const crc = Buffer.alloc(4);
    crc.writeUInt32BE(zlib.crc32(Buffer.concat([head.subarray(4), data])) >>> 0, 0);
    return Buffer.concat([head, data, crc]);
  };
  const ihdr = Buffer.alloc(13);
  ihdr.writeUInt32BE(width, 0);
  ihdr.writeUInt32BE(height, 4);
  ihdr.set([8, 2, 0, 0, 0], 8); // 8 bit, RGB
  const row = Buffer.concat([Buffer.from([0]), Buffer.from(Array.from({ length: width }, () => [r, g, b]).flat())]);
  const raw = Buffer.concat(Array.from({ length: height }, () => row));
  return Buffer.concat([Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]), chunk('IHDR', ihdr), chunk('IDAT', zlib.deflateSync(raw)), chunk('IEND', Buffer.alloc(0))]);
}
const PNG = solidPng(64, 48, [22, 119, 255]);

test('hồ sơ của tôi: tải ảnh đại diện, hiện ở trang và thanh tiêu đề, rồi gỡ', async ({ page }) => {
  const errors = collectErrors(page);
  await loginAs(page, employeeUser);
  await page.goto('/me/profile');
  const avatar = page.locator('main .ant-avatar').first();
  await expect(page.getByRole('button', { name: /Tải ảnh lên|Đổi ảnh/ })).toBeVisible();

  await page.locator('main input[type=file]').setInputFiles({ name: 'chan-dung.png', mimeType: 'image/png', buffer: PNG });
  await expect(page.getByText('Đã cập nhật ảnh đại diện.')).toBeVisible();
  // 2026-11-23: ảnh lưu dạng data URL dùng chung (URL blob bị thu hồi làm khung ảnh trang Hồ sơ không hiện) – kiểm ảnh thật sự nạp được.
  for (const img of [avatar.locator('img'), page.locator('header .ant-avatar img')]) {
    await expect(img).toHaveAttribute('src', /^data:image\//);
    await expect.poll(() => img.evaluate((el: HTMLImageElement) => el.complete && el.naturalWidth > 0)).toBe(true);
  }

  await page.getByRole('button', { name: 'Gỡ ảnh' }).first().click();
  await page.locator('.ant-modal-wrap:visible').getByRole('button', { name: 'Gỡ ảnh' }).click();
  await expect(page.getByText('Đã gỡ ảnh đại diện.')).toBeVisible();
  await expect(avatar.locator('img')).toHaveCount(0);
  expect(errors.filter((e) => !e.includes('404'))).toEqual([]);
});
