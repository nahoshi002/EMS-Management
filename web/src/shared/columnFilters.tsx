import { DeleteOutlined, FilterFilled, FilterOutlined, PlusOutlined, SaveOutlined, SearchOutlined } from '@ant-design/icons';
import { Alert, Badge, Button, DatePicker, Divider, Drawer, Dropdown, Input, InputNumber, Select, Space, Tooltip, Typography } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import type { Dayjs } from 'dayjs';
import { useState, type ReactNode } from 'react';
import { dayjs } from '@/shared/dates';
import { statusOptions } from '@/shared/StatusTag';
import { tx } from '@/i18n';

const t = tx.listFilter;

/** Cột lọc được do máy chủ trả trong `fields` của danh sách (khóa SortMap – ADR-0011). */
export interface ListField {
  name: string;
  kind: string;
  options?: string[] | null;
}

/** Một điều kiện: <c>field~text</c>, <c>field=a|b</c>, <c>field&gt;=x</c>, <c>field&lt;=y</c>. */
export interface ColumnFilter {
  field: string;
  op: '~' | '=' | '>=' | '<=';
  value: string;
}

export const toParam = (f: ColumnFilter) => `${f.field}${f.op}${f.value}`;

/** Tên trường của cột: dataIndex dạng chuỗi hoặc phần tử cuối của đường dẫn (vd ['customer','code'] → code). */
export function columnField(col: { dataIndex?: unknown; key?: unknown }): string | undefined {
  const d = col.dataIndex;
  if (typeof d === 'string') return d;
  if (Array.isArray(d) && d.length > 0) return String(d[d.length - 1]);
  return typeof col.key === 'string' ? col.key : undefined;
}

export function fieldLabel(name: string, labels?: Record<string, string>) {
  return labels?.[name] ?? t.fieldNames[name] ?? name;
}

function dateText(d: Dayjs | null | undefined) {
  return d ? d.format('YYYY-MM-DD') : null;
}

/** Ô lọc dưới biểu tượng phễu ở tiêu đề cột – theo kiểu cột. */
function FilterPanel({ field, filters, onChange, close }: {
  field: ListField;
  filters: ColumnFilter[];
  onChange: (field: string, next: ColumnFilter[]) => void;
  close: () => void;
}) {
  const mine = filters.filter((f) => f.field === field.name);
  const initialText = mine.find((f) => f.op === '~')?.value ?? '';
  const initialIn = mine.find((f) => f.op === '=')?.value.split('|').filter(Boolean) ?? [];
  const initialFrom = mine.find((f) => f.op === '>=')?.value ?? null;
  const initialTo = mine.find((f) => f.op === '<=')?.value ?? null;
  const [text, setText] = useState(initialText);
  const [values, setValues] = useState<string[]>(initialIn);
  const [from, setFrom] = useState<string | null>(initialFrom);
  const [to, setTo] = useState<string | null>(initialTo);

  const apply = () => {
    const next: ColumnFilter[] = [];
    if (field.kind === 'Text' && text.trim()) next.push({ field: field.name, op: '~', value: text.trim() });
    if ((field.kind === 'Enum' || field.kind === 'Bool') && values.length) next.push({ field: field.name, op: '=', value: values.join('|') });
    if ((field.kind === 'Date' || field.kind === 'DateTime' || field.kind === 'Number') && from) next.push({ field: field.name, op: '>=', value: from });
    if ((field.kind === 'Date' || field.kind === 'DateTime' || field.kind === 'Number') && to) next.push({ field: field.name, op: '<=', value: to });
    onChange(field.name, next);
    close();
  };
  const reset = () => {
    setText(''); setValues([]); setFrom(null); setTo(null);
    onChange(field.name, []);
    close();
  };

  let input: ReactNode = null;
  if (field.kind === 'Text')
    input = <Input autoFocus allowClear placeholder={t.contains} value={text} onChange={(e) => setText(e.target.value)} onPressEnter={apply} style={{ width: 220 }} />;
  else if (field.kind === 'Enum')
    input = <Select mode="multiple" allowClear style={{ width: 260 }} value={values} onChange={setValues} options={statusOptions(field.options ?? [])} />;
  else if (field.kind === 'Bool')
    input = <Select mode="multiple" allowClear style={{ width: 200 }} value={values} onChange={setValues} options={[{ value: 'true', label: t.yes }, { value: 'false', label: t.no }]} />;
  else if (field.kind === 'Date' || field.kind === 'DateTime')
    input = (
      <DatePicker.RangePicker format="DD/MM/YYYY" allowEmpty={[true, true]} placeholder={[t.from, t.to]}
        value={[from ? dayjs(from) : null, to ? dayjs(to) : null]}
        onChange={(v) => { setFrom(dateText(v?.[0])); setTo(dateText(v?.[1])); }} />
    );
  else if (field.kind === 'Number')
    input = (
      <Space>
        <InputNumber placeholder={t.from} value={from === null ? null : Number(from)} onChange={(v) => setFrom(v === null ? null : String(v))} />
        <InputNumber placeholder={t.to} value={to === null ? null : Number(to)} onChange={(v) => setTo(v === null ? null : String(v))} />
      </Space>
    );

  return (
    <div style={{ padding: 8 }} onKeyDown={(e) => e.stopPropagation()}>
      <Space direction="vertical">
        {input}
        <Space>
          <Button type="primary" size="small" icon={<SearchOutlined />} onClick={apply}>{t.apply}</Button>
          <Button size="small" onClick={reset}>{t.reset}</Button>
        </Space>
      </Space>
    </div>
  );
}

/**
 * Gắn ô lọc cho các cột có trường lọc được (máy chủ trả trong `fields`). Cột khác giữ nguyên.
 * Ghi nhãn cột vào <paramref name="labels"/> để khung tìm nâng cao dùng đúng tên hiển thị.
 */
export function decorateColumns<T>(
  columns: ColumnsType<T>,
  fields: ListField[] | null | undefined,
  filters: ColumnFilter[],
  setField: (field: string, next: ColumnFilter[]) => void,
  labels: Record<string, string>,
): ColumnsType<T> {
  if (!fields?.length) return columns;
  const byName = new Map(fields.map((f) => [f.name.toLowerCase(), f]));
  return columns.map((col) => {
    const name = columnField(col);
    const field = name ? byName.get(name.toLowerCase()) : undefined;
    if (!field || field.kind === 'Guid' || col.filterDropdown) return col;
    if (typeof col.title === 'string') labels[field.name] = col.title;
    const active = filters.some((f) => f.field === field.name);
    return {
      ...col,
      filtered: active,
      filterIcon: active ? <FilterFilled style={{ color: 'var(--ems-primary)' }} /> : <FilterOutlined />,
      filterDropdown: ({ close }) => <FilterPanel field={field} filters={filters} onChange={setField} close={close} />,
    };
  });
}

// ---------- Tìm nâng cao + bộ lọc đã lưu ----------

interface SavedFilter {
  name: string;
  filters: ColumnFilter[];
}

function storageKey(scope: string) {
  return `ems.savedFilters.${scope}`;
}

function readSaved(scope: string): SavedFilter[] {
  try {
    const raw = window.localStorage.getItem(storageKey(scope));
    return raw ? (JSON.parse(raw) as SavedFilter[]) : [];
  } catch {
    return [];
  }
}

function writeSaved(scope: string, list: SavedFilter[]) {
  try {
    window.localStorage.setItem(storageKey(scope), JSON.stringify(list));
  } catch {
    /* trình duyệt chặn lưu – bỏ qua, bộ lọc vẫn dùng được trong phiên */
  }
}

function ops(kind: string): ColumnFilter['op'][] {
  if (kind === 'Text') return ['~', '='];
  if (kind === 'Enum' || kind === 'Bool') return ['='];
  if (kind === 'Date' || kind === 'DateTime' || kind === 'Number') return ['>=', '<='];
  return ['='];
}

/** Nút "Tìm nâng cao" trên thanh công cụ: nhiều điều kiện (VÀ), lưu/xóa bộ lọc hay dùng trên trình duyệt. */
export function AdvancedSearch({ fields, filters, setFilters, labels, scope }: {
  fields: ListField[] | null | undefined;
  filters: ColumnFilter[];
  setFilters: (next: ColumnFilter[]) => void;
  labels: Record<string, string>;
  scope: string;
}) {
  const [open, setOpen] = useState(false);
  const [draft, setDraft] = useState<ColumnFilter[]>([]);
  // Bộ lọc đã lưu theo từng bảng (sửa lỗi 2026-11-29: các tab cùng trang dùng chung một danh sách, có bộ lọc với cột không tồn tại).
  // Chưa có bản theo bảng thì lấy bản cũ (theo trang), chỉ giữ bộ lọc có mọi cột còn trong bảng này.
  const [saved, setSaved] = useState<SavedFilter[]>(() => {
    const own = readSaved(scope);
    if (own.length > 0 || !scope.includes('#')) return own;
    const names = new Set((fields ?? []).map((f) => f.name));
    return readSaved(scope.split('#')[0]).filter((s) => s.filters.every((f) => names.has(f.field)));
  });
  const [name, setName] = useState('');
  const usable = (fields ?? []).filter((f) => f.kind !== 'Guid');

  const show = () => { setDraft(filters.length ? filters : []); setOpen(true); };
  const update = (i: number, patch: Partial<ColumnFilter>) => setDraft(draft.map((d, j) => (j === i ? { ...d, ...patch } : d)));
  const fieldOf = (n: string) => usable.find((f) => f.name === n);
  const save = () => {
    if (!name.trim()) return;
    const next = [...saved.filter((s) => s.name !== name.trim()), { name: name.trim(), filters: draft.filter((d) => d.value) }];
    setSaved(next); writeSaved(scope, next); setName('');
  };
  const remove = (n: string) => { const next = saved.filter((s) => s.name !== n); setSaved(next); writeSaved(scope, next); };

  return (
    <>
      <Space.Compact>
        <Badge count={filters.length} size="small">
          <Button icon={<FilterOutlined />} onClick={show}>{t.advanced}</Button>
        </Badge>
        {saved.length > 0 && (
          <Dropdown menu={{ items: saved.map((s) => ({ key: s.name, label: s.name })), onClick: ({ key }) => setFilters(saved.find((s) => s.name === key)?.filters ?? []) }}>
            <Button aria-label={t.saved} title={t.saved} icon={<SaveOutlined />} />
          </Dropdown>
        )}
        {filters.length > 0 && <Tooltip title={t.clearAll}><Button aria-label={t.clearAll} icon={<DeleteOutlined />} onClick={() => setFilters([])} /></Tooltip>}
      </Space.Compact>
      <Drawer open={open} onClose={() => setOpen(false)} title={t.advancedTitle} width={640} destroyOnHidden
        extra={<Space><Button onClick={() => setDraft([])}>{t.clearAll}</Button><Button type="primary" onClick={() => { setFilters(draft.filter((d) => d.value)); setOpen(false); }}>{t.apply}</Button></Space>}>
        {usable.length === 0 ? <Alert type="info" showIcon message={t.noFields} /> : (
          <Space direction="vertical" style={{ width: '100%' }}>
            <Typography.Text type="secondary">{t.advancedHint}</Typography.Text>
            {draft.map((d, i) => {
              const f = fieldOf(d.field);
              return (
                <Space key={i} wrap align="start">
                  <Select style={{ width: 180 }} value={d.field} aria-label={t.field}
                    options={usable.map((x) => ({ value: x.name, label: fieldLabel(x.name, labels) }))}
                    onChange={(v) => update(i, { field: v, op: ops(fieldOf(v)?.kind ?? 'Text')[0], value: '' })} />
                  <Select style={{ width: 120 }} value={d.op} aria-label={t.operator}
                    options={ops(f?.kind ?? 'Text').map((o) => ({ value: o, label: t.ops[o] }))} onChange={(v) => update(i, { op: v })} />
                  {f?.kind === 'Enum' || f?.kind === 'Bool' ? (
                    <Select mode="multiple" style={{ width: 220 }} aria-label={t.value} value={d.value ? d.value.split('|') : []}
                      options={f.kind === 'Bool' ? [{ value: 'true', label: t.yes }, { value: 'false', label: t.no }] : statusOptions(f.options ?? [])}
                      onChange={(v: string[]) => update(i, { value: v.join('|') })} />
                  ) : f?.kind === 'Date' || f?.kind === 'DateTime' ? (
                    <DatePicker format="DD/MM/YYYY" aria-label={t.value} value={d.value ? dayjs(d.value) : null}
                      onChange={(v) => update(i, { value: dateText(v) ?? '' })} />
                  ) : f?.kind === 'Number' ? (
                    <InputNumber aria-label={t.value} value={d.value ? Number(d.value) : null} onChange={(v) => update(i, { value: v === null ? '' : String(v) })} />
                  ) : (
                    <Input style={{ width: 220 }} aria-label={t.value} value={d.value} onChange={(e) => update(i, { value: e.target.value })} />
                  )}
                  <Button icon={<DeleteOutlined />} aria-label={t.removeCondition} onClick={() => setDraft(draft.filter((_, j) => j !== i))} />
                </Space>
              );
            })}
            <Button icon={<PlusOutlined />} onClick={() => setDraft([...draft, { field: usable[0].name, op: ops(usable[0].kind)[0], value: '' }])}>{t.addCondition}</Button>
            <Divider />
            <Typography.Text strong>{t.saveAs}</Typography.Text>
            <Space.Compact style={{ width: '100%' }}>
              <Input placeholder={t.saveName} value={name} onChange={(e) => setName(e.target.value)} aria-label={t.saveName} />
              <Button icon={<SaveOutlined />} onClick={save} disabled={!name.trim() || !draft.some((d) => d.value)}>{t.saveAs}</Button>
            </Space.Compact>
            <Typography.Text type="secondary">{t.savedHint}</Typography.Text>
            {saved.map((s) => (
              <Space key={s.name}>
                <Button type="link" onClick={() => setDraft(s.filters)}>{s.name}</Button>
                <Button size="small" danger icon={<DeleteOutlined />} aria-label={t.deleteSaved} onClick={() => remove(s.name)} />
              </Space>
            ))}
          </Space>
        )}
      </Drawer>
    </>
  );
}
