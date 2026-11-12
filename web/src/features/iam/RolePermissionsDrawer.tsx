import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Alert, App, AutoComplete, Button, Drawer, Input, Space, Table, Typography } from 'antd';
import { useEffect, useMemo, useRef, useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { ApiError, errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';

type Role = Schemas['RoleDto'];
type Permission = Schemas['PermissionDto'];

/** Gợi ý phạm vi dữ liệu (cùng tên RoleScopeType); API nhận chuỗi tự do. */
const SCOPE_SUGGESTIONS = ['Company', 'Department', 'Self', 'Assigned_Record'].map((s) => ({
  value: s,
  label: `${s} – ${vi.user.scopeTypes[s]}`,
}));

/** FR-IAM-002: thay toàn bộ tập quyền của vai trò (PUT, If-Match). */
export function RolePermissionsDrawer({ role, onClose }: { role: Role | null; onClose: () => void }) {
  const { can } = useAuth();
  const canEdit = can(P.role.update);
  const queryClient = useQueryClient();
  const { message } = App.useApp();
  const [filter, setFilter] = useState('');
  const [selected, setSelected] = useState<Map<string, string>>(new Map());
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);
  /** Khi gặp 412: tải bản mới nhưng giữ lựa chọn của người dùng (không ghi đè bằng dữ liệu máy chủ). */
  const keepSelection = useRef(false);

  const detail = useQuery({
    queryKey: ['role', 'detail', role?.id],
    queryFn: () => unwrap(api.GET('/api/v1/Role/{id}', { params: { path: { id: role!.id } } })),
    enabled: role !== null,
  });

  const all = useQuery({
    queryKey: ['permission', 'all'],
    queryFn: () => unwrap(api.GET('/api/v1/Permission')),
    enabled: role !== null && can(P.permission.read),
    staleTime: 5 * 60_000,
  });

  useEffect(() => {
    if (!detail.data) return;
    if (keepSelection.current) {
      keepSelection.current = false;
      return;
    }
    setError(null);
    setSelected(new Map(detail.data.permissions.map((p) => [p.permissionId, p.scopePolicy])));
  }, [detail.data]);

  const rows = useMemo(() => {
    const source: Permission[] =
      all.data ??
      (detail.data?.permissions ?? []).map((p) => ({
        id: p.permissionId,
        code: p.permissionCode,
        resource: p.permissionCode.split('.').slice(0, 2).join('.'),
        action: p.permissionCode.split('.').slice(2).join('.'),
        sensitiveField: null,
      }));
    const f = filter.trim().toLowerCase();
    return source.filter((p) => !f || p.code.toLowerCase().includes(f)).sort((a, b) => a.code.localeCompare(b.code));
  }, [all.data, detail.data, filter]);

  const save = async () => {
    if (!detail.data) return;
    setSaving(true);
    setError(null);
    try {
      await unwrap(
        api.PUT('/api/v1/Role/{id}/Permissions', {
          params: { path: { id: detail.data.id } },
          body: { permissions: [...selected].map(([permissionId, scopePolicy]) => ({ permissionId, scopePolicy: scopePolicy.trim() || 'Company' })) },
          headers: ifMatch(detail.data.rowVersion),
        }),
      );
      await queryClient.invalidateQueries({ queryKey: ['role'] });
      message.success(vi.common.saved);
    } catch (e) {
      // 412: tập quyền đã bị người khác đổi – tải lại bản mới, giữ lựa chọn hiện tại để người dùng xem lại rồi lưu.
      if (e instanceof ApiError && e.isVersionConflict) {
        keepSelection.current = true;
        await detail.refetch();
        setError(`${vi.errors.conflictTitle}. ${vi.errors.conflictBody}`);
      } else {
        setError(errorMessage(e));
      }
    } finally {
      setSaving(false);
    }
  };

  return (
    <Drawer
      open={role !== null}
      onClose={onClose}
      width={900}
      title={role ? `${vi.role.permissions} · ${role.code}` : ''}
      extra={
        canEdit && (
          <Button type="primary" loading={saving} onClick={() => void save()} disabled={!detail.data}>
            {vi.common.save}
          </Button>
        )
      }
    >
      {error && <Alert type="warning" showIcon message={error} style={{ marginBottom: 16 }} />}
      {detail.error && <Alert type="error" showIcon message={errorMessage(detail.error)} style={{ marginBottom: 16 }} />}
      <Space style={{ marginBottom: 12 }}>
        <Input.Search allowClear placeholder={vi.role.filter} onSearch={setFilter} onChange={(e) => !e.target.value && setFilter('')} style={{ width: 300 }} />
        <Typography.Text type="secondary">{vi.role.selected(selected.size)}</Typography.Text>
      </Space>
      <Table<Permission>
        rowKey="id"
        size="small"
        loading={detail.isFetching || all.isFetching}
        dataSource={rows}
        pagination={{ pageSize: 50, hideOnSinglePage: true }}
        rowSelection={
          canEdit
            ? {
                selectedRowKeys: [...selected.keys()],
                preserveSelectedRowKeys: true,
                onChange: (keys) => {
                  setSelected((prev) => new Map(keys.map((k) => [String(k), prev.get(String(k)) ?? 'Company'])));
                },
              }
            : undefined
        }
        columns={[
          { title: vi.common.code, dataIndex: 'code' },
          { title: vi.role.sensitiveField, dataIndex: 'sensitiveField', width: 160 },
          {
            title: vi.role.scopePolicy,
            width: 240,
            render: (_, p) =>
              selected.has(p.id) ? (
                canEdit ? (
                  <AutoComplete
                    size="small"
                    style={{ width: '100%' }}
                    options={SCOPE_SUGGESTIONS}
                    value={selected.get(p.id)}
                    onChange={(v: string) => setSelected((prev) => new Map(prev).set(p.id, v))}
                  />
                ) : (
                  selected.get(p.id)
                )
              ) : null,
          },
        ]}
      />
    </Drawer>
  );
}
