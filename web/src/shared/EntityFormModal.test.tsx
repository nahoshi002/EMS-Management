import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { Form, Input } from 'antd';
import { describe, expect, it, vi as vitest } from 'vitest';
import { ApiError } from '@/api/problem';
import { vi } from '@/i18n/vi';
import { renderWithProviders } from '@/test/render';
import { EntityFormModal } from './EntityFormModal';

interface Branch {
  id: string;
  code: string;
  name: string;
  rowVersion: string;
}

const original: Branch = { id: 'b1', code: 'CN01', name: 'Chi nhánh cũ', rowVersion: 'v1' };
const latest: Branch = { id: 'b1', code: 'CN01', name: 'Người khác đã sửa', rowVersion: 'v2' };

function setup(update: (e: Branch, v: { code: string; name: string }, rv: string) => Promise<unknown>) {
  const onClose = vitest.fn();
  const reload = vitest.fn(async () => latest);
  renderWithProviders(
    <EntityFormModal<Branch, { code: string; name: string }>
      open
      title="Sửa"
      entity={original}
      toValues={(b) => ({ code: b.code, name: b.name })}
      create={vitest.fn()}
      update={update}
      reload={reload}
      compare={[
        { name: 'code', label: 'Mã' },
        { name: 'name', label: 'Tên' },
      ]}
      invalidate={[['branch']]}
      onClose={onClose}
    >
      {() => (
        <>
          <Form.Item name="code" label="Mã">
            <Input />
          </Form.Item>
          <Form.Item name="name" label="Tên">
            <Input />
          </Form.Item>
        </>
      )}
    </EntityFormModal>,
  );
  return { onClose, reload };
}

const conflict = () => new ApiError(412, { title: 'Phiên bản hồ sơ đã thay đổi', errorCode: 'VERSION_MISMATCH' });

// Gõ phím bằng userEvent chậm khi cả bộ test chạy song song (vượt 5 giây mặc định) – chỉ nới thời gian chờ, không đổi điều kiện kiểm tra.
describe('EntityFormModal – xung đột phiên bản (412)', { timeout: 15_000 }, () => {
  it('gửi If-Match theo Row_Version của bản đang mở', async () => {
    const update = vitest.fn(async () => ({}));
    const { onClose } = setup(update);
    await userEvent.click(screen.getByRole('button', { name: vi.common.save }));
    await waitFor(() => expect(onClose).toHaveBeenCalled());
    expect(update).toHaveBeenCalledWith(original, { code: 'CN01', name: 'Chi nhánh cũ' }, 'v1');
  });

  it('giữ bản nháp của người dùng, hiện bản mới trên máy chủ và cho lưu đè bằng Row_Version mới', async () => {
    const update = vitest.fn().mockRejectedValueOnce(conflict()).mockResolvedValueOnce({});
    const { onClose, reload } = setup(update);

    const name = screen.getByLabelText('Tên');
    await userEvent.clear(name);
    await userEvent.type(name, 'Bản nháp của tôi');
    await userEvent.click(screen.getByRole('button', { name: vi.common.save }));

    expect(await screen.findByText(vi.errors.conflictTitle)).toBeInTheDocument();
    expect(reload).toHaveBeenCalledWith('b1');
    expect(screen.getByText('Người khác đã sửa')).toBeInTheDocument();
    expect(screen.getByLabelText('Tên')).toHaveValue('Bản nháp của tôi');
    expect(onClose).not.toHaveBeenCalled();

    await userEvent.click(screen.getByRole('button', { name: vi.errors.conflictUseMine }));
    await waitFor(() => expect(onClose).toHaveBeenCalled());
    expect(update).toHaveBeenLastCalledWith(original, { code: 'CN01', name: 'Bản nháp của tôi' }, 'v2');
  });

  it('chọn lấy bản mới thì nạp giá trị máy chủ vào biểu mẫu', async () => {
    const update = vitest.fn().mockRejectedValueOnce(conflict());
    setup(update);
    await userEvent.type(screen.getByLabelText('Tên'), ' x');
    await userEvent.click(screen.getByRole('button', { name: vi.common.save }));
    await userEvent.click(await screen.findByRole('button', { name: vi.errors.conflictUseServer }));
    expect(screen.getByLabelText('Tên')).toHaveValue('Người khác đã sửa');
    expect(screen.queryByText(vi.errors.conflictTitle)).not.toBeInTheDocument();
  });

  it('lỗi trường từ máy chủ hiện ngay dưới ô nhập', async () => {
    const update = vitest.fn().mockRejectedValueOnce(
      new ApiError(400, { title: 'Dữ liệu không hợp lệ', fieldErrors: { Name: ['Tên quá dài.'] } }),
    );
    setup(update);
    await userEvent.click(screen.getByRole('button', { name: vi.common.save }));
    expect(await screen.findByText('Tên quá dài.')).toBeInTheDocument();
  });
});
