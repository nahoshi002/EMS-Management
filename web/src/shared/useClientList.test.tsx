import { fireEvent, render, screen, within } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import { vi } from '@/i18n/vi';
import { ClientTable } from './ClientTable';
import { fold, inferField, matchesFilter } from './useClientList';

describe('useClientList – lọc trên trình duyệt (2026-11-28)', () => {
  it('tìm không dấu', () => {
    expect(fold('Nguyễn Văn Đức')).toBe('nguyen van duc');
  });

  it('suy kiểu cột từ dữ liệu', () => {
    expect(inferField('status', ['Draft', 'Active', 'Draft'])).toEqual({ name: 'status', kind: 'Enum', options: ['Active', 'Draft'] });
    expect(inferField('code', ['KNOI', 'KNGOAI'])?.kind).toBe('Text'); // mã chữ hoa không phải liệt kê
    expect(inferField('startDate', ['2026-11-01', null])?.kind).toBe('Date');
    expect(inferField('createdAt', ['2026-11-01T03:00:00Z'])?.kind).toBe('DateTime');
    expect(inferField('amount', [1, 2.5])?.kind).toBe('Number');
    expect(inferField('active', [true, false])?.kind).toBe('Bool');
    expect(inferField('departmentId', ['3f2504e0-4f89-11d3-9a0c-0305e82c3301'])?.kind).toBe('Guid');
    expect(inferField('note', [null, undefined, ''])).toBeNull();
  });

  it('điều kiện lọc cùng ngữ nghĩa với máy chủ', () => {
    expect(matchesFilter('Khoa Ngoại', 'Text', { field: 'name', op: '~', value: 'ngoai' })).toBe(true);
    expect(matchesFilter('Draft', 'Enum', { field: 'status', op: '=', value: 'Active|Draft' })).toBe(true);
    expect(matchesFilter('Closed', 'Enum', { field: 'status', op: '=', value: 'Active|Draft' })).toBe(false);
    expect(matchesFilter(5, 'Number', { field: 'n', op: '>=', value: '5' })).toBe(true);
    expect(matchesFilter('2026-11-30', 'Date', { field: 'd', op: '<=', value: '2026-11-30' })).toBe(true);
    expect(matchesFilter(null, 'Date', { field: 'd', op: '>=', value: '2026-11-01' })).toBe(false);
  });
});

describe('ClientTable', () => {
  const rows = Array.from({ length: 25 }, (_, i) => ({ id: String(i), code: `M${String(i).padStart(2, '0')}`, name: i === 7 ? 'Nguyễn Đức' : `Tên ${i}` }));
  const columns = [{ title: 'Mã', dataIndex: 'code' }, { title: 'Tên', dataIndex: 'name' }];

  it('phân trang 10 dòng và tìm không dấu trên mọi trang', () => {
    render(<ClientTable rowKey="id" dataSource={rows} columns={columns} />);
    expect(document.querySelectorAll('.ant-table-tbody tr.ant-table-row')).toHaveLength(10);
    const box = screen.getByPlaceholderText(vi.common.searchPlaceholder);
    fireEvent.change(box, { target: { value: 'nguyen duc' } });
    fireEvent.keyDown(box, { key: 'Enter', code: 'Enter', keyCode: 13 });
    const body = document.querySelector('.ant-table-tbody') as HTMLElement;
    expect(within(body).getAllByRole('row')).toHaveLength(1);
    expect(within(body).getByText('M07')).toBeInTheDocument();
  });

  it('bảng ít dòng không hiện ô tìm, không hiện phân trang', () => {
    render(<ClientTable rowKey="id" dataSource={rows.slice(0, 3)} columns={columns} />);
    expect(screen.queryByPlaceholderText(vi.common.searchPlaceholder)).toBeNull();
    expect(document.querySelector('.ant-pagination')).toBeNull();
  });
});
