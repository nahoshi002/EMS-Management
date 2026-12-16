import dayjs from 'dayjs';
import { describe, expect, it } from 'vitest';
import { renderNameTemplate } from './AttachmentUploadModal';
import { ATTACHMENT_CONTEXTS, previewNumber } from './DocumentTypesPage';

// TN-12 (chốt 2026-12-10): mẫu tên khi tải tệp đính kèm và ví dụ số theo mẫu trên màn Loại văn bản.
describe('renderNameTemplate', () => {
  const today = dayjs('2026-12-10');

  it('fills employee and record tokens', () => {
    expect(renderNameTemplate('Chứng chỉ – {ma_nv} {ten_nv}', { employeeCode: 'DD01', employeeName: 'Điều dưỡng Một' }, today))
      .toBe('Chứng chỉ – DD01 Điều dưỡng Một');
    expect(renderNameTemplate('Biên bản {ma_ho_so} ngày {ngay}', { recordCode: 'KK-001' }, today)).toBe('Biên bản KK-001 ngày 10/12/2026');
  });

  it('drops missing tokens and a dangling dash', () => {
    expect(renderNameTemplate('Chứng chỉ – {ma_nv} {ten_nv}', undefined, today)).toBe('Chứng chỉ');
    expect(renderNameTemplate('  ', undefined, today)).toBe('');
    expect(renderNameTemplate('{la} x', undefined, today)).toBe('x');
  });
});

describe('previewNumber', () => {
  it('renders the pattern like the server', () => {
    expect(previewNumber('{so}/{ky_hieu}-{co_quan}', 'QĐ')).toBe('12/QĐ-BVHN'); // bệnh viện ban hành
    expect(previewNumber('{so}/{ky_hieu}-{co_quan}', 'BB', 'Document')).toBe('12/BB-KCC'); // khoa tự ban hành
    expect(previewNumber('{so}/{ky_hieu}-{co_quan}-{don_vi_soan}', 'QĐ')).toBe('12/QĐ-BVHN-TCCB');
    expect(previewNumber('{so}/{nam}', 'CV')).toBe(`12/${dayjs().format('YYYY')}`);
  });

  it('shows nothing until the pattern has {so}', () => {
    expect(previewNumber('{ky_hieu}', 'QĐ')).toBe('');
    expect(previewNumber(null, 'QĐ')).toBe('');
  });
});

it('lists the 14 attachment locations known to the server', () => {
  expect(ATTACHMENT_CONTEXTS).toHaveLength(14);
  expect(ATTACHMENT_CONTEXTS).toContain('CER.Credential');
});
