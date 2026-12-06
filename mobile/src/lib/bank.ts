import { api, unwrap, type Schemas } from '@/api/client';
import { appendPhoto, postForm, type Photo } from './face';

/**
 * Tài khoản nhận lương trên app (bước 7 – chủ dự án chốt 2026-12-06; Android và iOS): xem tài khoản của mình (che số), khai tài khoản mới → chụp chứng từ có tên
 * chủ tài khoản (thẻ ngân hàng/sao kê) → trình duyệt. Hồ sơ chỉ dùng tài khoản mới sau khi Nhân sự duyệt.
 */
export type BankAccount = Schemas['EmployeeBankAccountViewDto'];
export type Bank = Schemas['BankView'];

/** Chỉ hiện 4 số cuối trên màn hình (tránh lộ khi đưa điện thoại cho người khác xem). */
export const maskNumber = (n: string) => (n.length <= 4 ? '••••' : `••••${n.slice(-4)}`);

/** Số tài khoản hợp lệ như máy chủ kiểm (B2): chỉ chữ số, dài 6–19. */
export const validAccountNumber = (n: string) => /^\d{6,19}$/.test(n.trim());

export const listBanks = () => unwrap(api.GET('/api/v1/Bank'));

export const myBankAccounts = () => unwrap(api.GET('/api/v1/My_Profile/Bank_Account'));

export const declareBankAccount = (bankCode: string, accountNumber: string, holderName: string) =>
  unwrap(api.POST('/api/v1/Employee_Change_Request/Bank_Account', { body: { bankCode, accountNumber: accountNumber.trim(), holderName, reason: null } }));

/** Tải ảnh chứng từ cho đề nghị rồi trình duyệt (đề nghị tài khoản luôn cần chứng từ). */
export async function attachAndSubmit(changeRequestId: string, photo: Photo): Promise<void> {
  const form = new FormData();
  await appendPhoto(form, 'file', photo);
  await postForm(`/api/v1/Employee_Change_Request/${changeRequestId}/Evidence`, form);
  await unwrap(api.POST('/api/v1/Employee_Change_Request/{id}/Submit', { params: { path: { id: changeRequestId } } }));
}
