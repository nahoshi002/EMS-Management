import { fireEvent, screen, waitFor } from '@testing-library/react';
import { Form } from 'antd';
import { StrictMode } from 'react';
import { describe, expect, it, vi as vitest } from 'vitest';
import { renderWithProviders } from '@/test/render';

vitest.mock('@/auth/AuthContext', () => ({ useAuth: () => ({ can: () => false }) }));
const { DEFAULT_FORMULA, FormulaFields } = await import('./FormulaEditor');

// Form antd đầy đủ chậm khi cả bộ test chạy song song (vượt 5 giây mặc định) – chỉ nới thời gian chờ, như EntityFormModal.test.
describe('FormulaFields', { timeout: 15_000 }, () => {
  it('thêm khấu trừ: mặc định tính trên lương cơ bản', async () => {
    renderWithProviders(
      <StrictMode><Form preserve={false} initialValues={{ formula: DEFAULT_FORMULA }}>
        <FormulaFields name="formula" />
      </Form></StrictMode>,
    );
    fireEvent.click(screen.getByRole('button', { name: 'Thêm khấu trừ' }));
    // Ô 'Tính trên' trống = lương cơ bản (giá trị mặc định của add() bị antd bỏ khi StrictMode + preserve=false, nên không dựa vào nó).
    await waitFor(() => expect(screen.getByText('Lương cơ bản')).toBeTruthy());
  });
});
