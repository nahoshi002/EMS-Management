import { apiUrl } from './helpers';

/** Dừng sớm với thông báo rõ khi API dev chưa chạy (thay vì hàng loạt test hết giờ). */
export default async function globalSetup(): Promise<void> {
  try {
    const res = await fetch(`${apiUrl}/health/ready`);
    if (!res.ok) throw new Error(`HTTP ${res.status}`);
  } catch (e) {
    throw new Error(`API chưa sẵn sàng tại ${apiUrl}/health/ready (${String(e)}). Hãy chạy Ems.Api (Development, LocalDB) trước khi chạy E2E.`);
  }
}
