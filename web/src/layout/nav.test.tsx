import { describe, expect, it } from 'vitest';
import { isGroup, visibleNav } from './nav';

const canAnyOf = (granted: string[]) => (perms: readonly string[]) => perms.length === 0 || perms.some((p) => granted.includes(p));

const paths = (items: ReturnType<typeof visibleNav>) => items.flatMap((i) => (isGroup(i) ? i.children.map((c) => c.path) : [i.path]));

describe('menu theo quyền', () => {
  it('không có quyền nghiệp vụ → chỉ còn trang chủ', () => {
    expect(paths(visibleNav(canAnyOf([])))).toEqual(['/']);
  });

  it('ADMIN (IAM + ORG, không HR/DOC/duyệt) không thấy nhân viên, văn bản, hộp việc duyệt', () => {
    const admin = ['IAM.User.Read', 'IAM.Role.Read', 'ORG.Branch.Read', 'ORG.Department.Read', 'ORG.Position.Read'];
    const visible = paths(visibleNav(canAnyOf(admin)));
    expect(visible).toEqual(['/', '/org/branches', '/org/departments', '/org/positions', '/iam/users', '/iam/roles']);
    expect(visible).not.toContain('/hr/employees');
    expect(visible).not.toContain('/doc/documents');
    expect(visible).not.toContain('/approvals');
  });

  it('nhóm không còn mục con thì bị ẩn', () => {
    const items = visibleNav(canAnyOf(['SYS.WorkflowTask.Decide']));
    expect(items.filter(isGroup)).toHaveLength(0);
    expect(paths(items)).toEqual(['/', '/approvals']);
  });
});
