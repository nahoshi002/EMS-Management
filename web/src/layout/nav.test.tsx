import { describe, expect, it } from 'vitest';
import { isGroup, visibleNav } from './nav';

const canAnyOf = (granted: string[]) => (perms: readonly string[]) => perms.length === 0 || perms.some((p) => granted.includes(p));

const paths = (items: ReturnType<typeof visibleNav>) => items.flatMap((i) => (isGroup(i) ? i.children.map((c) => c.path) : [i.path]));

describe('menu theo quyền', () => {
  it('nhân viên chỉ có quyền xem phiếu lương của mình → nhóm Tiền lương chỉ có Phiếu lương', () => {
    const groups = visibleNav(canAnyOf(['PAY.Payslip.Read'])).filter(isGroup);
    expect(groups.map((g) => g.key)).toEqual(['pay']);
    expect(groups[0].children.map((c) => c.path)).toEqual(['/pay/payslips']);
  });

  it('không có quyền nghiệp vụ → chỉ còn trang chủ và thông báo của tôi', () => {
    expect(paths(visibleNav(canAnyOf([])))).toEqual(['/', '/notifications']);
  });

  it('ADMIN (IAM + ORG) không thấy nhân sự, văn bản, thiết bị, đào tạo, email, hộp việc duyệt (AC12)', () => {
    const admin = ['IAM.User.Read', 'IAM.Role.Read', 'ORG.Branch.Read', 'ORG.Department.Read', 'ORG.Position.Read'];
    const visible = paths(visibleNav(canAnyOf(admin)));
    // Sắp xếp menu 2026-12-06: thông báo lên khu "việc của tôi" trên cùng, Quản trị (tổ chức, phân quyền) xuống cuối.
    expect(visible).toEqual(['/', '/notifications', '/org/branches', '/org/departments', '/org/positions', '/iam/users', '/iam/roles']);
    for (const hidden of ['/hr/employees', '/doc/documents', '/approvals', '/ast/equipment', '/eqc/certificates', '/cer/credentials', '/trn/courses', '/eml/campaigns', '/time/attendance', '/pay/periods', '/pay/payslips', '/fin/requests', '/fin/payments', '/pur/orders', '/inv/stock', '/prj/projects', '/rsk/risks', '/crm/customers', '/case/cases', '/sys/workflows', '/sys/imports'])   {
      expect(visible).not.toContain(hidden);
    }
  });

  it('nhóm không còn mục con thì bị ẩn', () => {
    const items = visibleNav(canAnyOf(['SYS.WorkflowTask.Decide']));
    expect(items.filter(isGroup)).toHaveLength(0);
    expect(paths(items)).toEqual(['/', '/approvals', '/notifications']);
  });

  it('chỉ có quyền xem thiết bị → nhóm Thiết bị chỉ có Thiết bị và Phiếu bảo trì (cùng quyền xem)', () => {
    const items = visibleNav(canAnyOf(['AST.Equipment.Read']));
    const groups = items.filter(isGroup);
    expect(groups.map((g) => g.key)).toEqual(['ast']);
    // 2026-11-22: màn Phiếu bảo trì (GET /Maintenance_Request) dùng quyền xem thiết bị → hiện cùng mục Thiết bị.
    expect(groups[0].children.map((c) => c.path)).toEqual(['/ast/equipment', '/ast/maintenance']);
  });
});
