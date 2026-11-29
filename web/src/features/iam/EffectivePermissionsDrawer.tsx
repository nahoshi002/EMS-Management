import { useQuery } from '@tanstack/react-query';
import { Alert, Collapse, Drawer, Empty, Input, List, Space, Tag, Tooltip, Typography } from 'antd';
import { useMemo, useState } from 'react';
import { api, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { vi } from '@/i18n/vi';

type Effective = Schemas['EffectivePermissionDto'];
const r = vi.role;
const MODULE_ORDER = ['ORG', 'IAM', 'HR', 'CER', 'TRN', 'TIME', 'PAY', 'AST', 'EQC', 'DOC', 'EML', 'FIN', 'PUR', 'INV', 'PRJ', 'RSK', 'CRM', 'CASE', 'SYS'];

function scopeText(s: Schemas['EffectivePermissionSourceDto']): string {
  const scope = s.scopeName ?? vi.user.scopeTypes[s.scope] ?? s.scope;
  return s.scope === s.assignedScope && s.scopeId === s.assignedScopeId ? scope : `${scope} (${r.policies[s.policy] ?? s.policy})`;
}

/** Người dùng làm được gì (chốt 2026-11-14): quyền hiệu lực theo phân hệ, phạm vi thực sau giới hạn, vai trò nguồn. */
export function EffectivePermissionsDrawer({ user, onClose }: { user: { id: string; loginName: string } | null; onClose: () => void }) {
  const [filter, setFilter] = useState('');
  const q = useQuery({
    queryKey: ['user', 'effective', user?.id],
    queryFn: () => unwrap(api.GET('/api/v1/User/{id}/Effective_Permissions', { params: { path: { id: user!.id } } })),
    enabled: user !== null,
  });
  const groups = useMemo(() => {
    const f = filter.trim().toLowerCase();
    const rows = (q.data ?? []).filter((p) => !f || p.name.toLowerCase().includes(f) || p.code.toLowerCase().includes(f) || p.description.toLowerCase().includes(f));
    return [...new Set(rows.map((p) => p.module))]
      .sort((a, b) => (MODULE_ORDER.indexOf(a) + 1 || 99) - (MODULE_ORDER.indexOf(b) + 1 || 99))
      .map((m) => ({ module: m, items: rows.filter((p) => p.module === m) }));
  }, [q.data, filter]);

  return (
    <Drawer open={user !== null} onClose={onClose} width={860} destroyOnHidden title={user ? `${r.effective} · ${user.loginName}` : ''}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      <Alert type="info" showIcon message={r.effectiveIntro} style={{ marginBottom: 12 }} />
      <Input.Search allowClear placeholder={r.filter} onSearch={setFilter} onChange={(e) => !e.target.value && setFilter('')} style={{ width: 320, marginBottom: 12 }} />
      {q.data && q.data.length === 0 && <Empty />}
      <Collapse
        size="small"
        items={groups.map((g) => ({
          key: g.module,
          label: <Space><Typography.Text strong>{r.modules[g.module] ?? g.module}</Typography.Text><Typography.Text type="secondary">{g.items.length}</Typography.Text></Space>,
          children: (
            <List<Effective>
              size="small"
              dataSource={g.items}
              renderItem={(p) => (
                <List.Item data-permission={p.code}>
                  <Space direction="vertical" size={0} style={{ width: '100%' }}>
                    <Space size={4} wrap>
                      <Typography.Text strong>{p.name}</Typography.Text>
                      {p.sensitive && <Tooltip title={r.tagHelp.sensitive}><Tag color="red">{r.tags.sensitive}</Tag></Tooltip>}
                      {p.companyWideOnly && <Tooltip title={r.tagHelp.companyWide}><Tag color="gold">{r.tags.companyWide}</Tag></Tooltip>}
                    </Space>
                    {p.description && <Typography.Text type="secondary">{p.description}</Typography.Text>}
                    {p.sources.map((s, i) => (
                      <Typography.Text key={i} style={{ fontSize: 12 }}>
                        {`${r.actualScope}: `}<Typography.Text strong style={{ fontSize: 12 }}>{scopeText(s)}</Typography.Text>{` · ${r.via} ${s.roleCode} – ${s.roleName}`}
                      </Typography.Text>
                    ))}
                  </Space>
                </List.Item>
              )}
            />
          ),
        }))}
      />
    </Drawer>
  );
}
