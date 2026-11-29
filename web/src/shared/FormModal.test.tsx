import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { Form, Input } from 'antd';
import { describe, expect, it, vi as vitest } from 'vitest';
import { ApiError } from '@/api/problem';
import { vi } from '@/i18n/vi';
import { renderWithProviders } from '@/test/render';
import { FormModal } from './FormModal';

type Values = { name: string; note: string };
const conflict = () => new ApiError(412, { title: 'Phiên bản hồ sơ đã thay đổi', errorCode: 'VERSION_MISMATCH' });

function setup(onSubmit: (v: Values, rv?: string) => Promise<unknown>) {
  const onClose = vitest.fn();
  const reload = vitest.fn(async () => ({ values: { name: 'Người khác đã sửa', note: 'ghi chú mới' }, rowVersion: 'v2' }));
  renderWithProviders(
    <FormModal<Values>
      open
      title="Sửa"
      initialValues={{ name: 'Tên cũ', note: 'ghi chú' }}
      versioned={{ rowVersion: 'v1', reload, compare: [{ name: 'name', label: 'Tên' }, { name: 'note', label: 'Ghi chú' }] }}
      onSubmit={onSubmit}
      onClose={onClose}
    >
      <Form.Item name="name" label="Tên"><Input /></Form.Item>
      <Form.Item name="note" label="Ghi chú"><Input /></Form.Item>
    </FormModal>,
  );
  return { onClose, reload };
}

// Gõ phím bằng userEvent chậm khi cả bộ test chạy song song – chỉ nới thời gian chờ (như EntityFormModal.test).
describe('FormModal – xung đột phiên bản (412) cho form sửa có versioned (ui-gaps 2026-11-22)', { timeout: 15_000 }, () => {
  it('gửi Row_Version của bản đang mở', async () => {
    const submit = vitest.fn(async () => ({}));
    const { onClose } = setup(submit);
    await userEvent.click(screen.getByRole('button', { name: vi.common.save }));
    await waitFor(() => expect(onClose).toHaveBeenCalled());
    expect(submit).toHaveBeenCalledWith({ name: 'Tên cũ', note: 'ghi chú' }, 'v1');
  });

  it('412 → giữ nội dung đang nhập, hiện bản mới; lưu đè gửi Row_Version mới', async () => {
    const submit = vitest.fn().mockRejectedValueOnce(conflict()).mockResolvedValueOnce({});
    const { onClose, reload } = setup(submit);
    const name = screen.getByLabelText('Tên');
    await userEvent.clear(name);
    await userEvent.type(name, 'Bản của tôi');
    await userEvent.click(screen.getByRole('button', { name: vi.common.save }));

    expect(await screen.findByText(vi.errors.conflictTitle)).toBeInTheDocument();
    expect(reload).toHaveBeenCalled();
    expect(screen.getByText('Người khác đã sửa')).toBeInTheDocument();
    expect(screen.getByLabelText('Tên')).toHaveValue('Bản của tôi');
    expect(screen.getByRole('button', { name: vi.common.save })).toBeDisabled();

    await userEvent.click(screen.getByRole('button', { name: vi.errors.conflictUseMine }));
    await waitFor(() => expect(onClose).toHaveBeenCalled());
    expect(submit).toHaveBeenLastCalledWith({ name: 'Bản của tôi', note: 'ghi chú' }, 'v2');
  });

  it('lấy bản mới → nạp giá trị máy chủ, lần lưu sau dùng Row_Version mới', async () => {
    const submit = vitest.fn().mockRejectedValueOnce(conflict()).mockResolvedValueOnce({});
    const { onClose } = setup(submit);
    await userEvent.click(screen.getByRole('button', { name: vi.common.save }));
    await userEvent.click(await screen.findByRole('button', { name: vi.errors.conflictUseServer }));
    expect(screen.getByLabelText('Tên')).toHaveValue('Người khác đã sửa');
    expect(screen.queryByText(vi.errors.conflictTitle)).not.toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: vi.common.save }));
    await waitFor(() => expect(onClose).toHaveBeenCalled());
    expect(submit).toHaveBeenLastCalledWith({ name: 'Người khác đã sửa', note: 'ghi chú mới' }, 'v2');
  });

  it('form không khai báo versioned: 412 chỉ báo lỗi như trước', async () => {
    const onClose = vitest.fn();
    renderWithProviders(
      <FormModal<Values> open title="Sửa" initialValues={{ name: 'a', note: '' }} onSubmit={async () => { throw conflict(); }} onClose={onClose}>
        <Form.Item name="name" label="Tên"><Input /></Form.Item>
      </FormModal>,
    );
    await userEvent.click(screen.getByRole('button', { name: vi.common.save }));
    expect(await screen.findByText('Phiên bản hồ sơ đã thay đổi', { exact: false })).toBeInTheDocument();
    expect(screen.queryByText(vi.errors.conflictTitle)).not.toBeInTheDocument();
  });
});
