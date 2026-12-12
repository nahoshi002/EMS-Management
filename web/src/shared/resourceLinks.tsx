import { Typography } from 'antd';
import { Link } from 'react-router-dom';
import { shortId } from './format';

/**
 * Loại hồ sơ nguồn (Resource_Type / Source_Type) → màn hình mở được bằng ?<tham số>=<id>.
 * Loại chưa có màn hình web hiện mã rút gọn.
 */
const RESOURCE_PAGES: Record<string, { path: string; param?: string }> = {
  Department: { path: '/org/departments' },
  Employee: { path: '/hr/employees' },
  Employee_Contract: { path: '/hr/employees', param: 'contract' },
  Employee_Decision: { path: '/hr/employees', param: 'decision' },
  Employee_Evaluation: { path: '/hr/evaluations' },
  Employee_Probation: { path: '/hr/probations' },
  Employee_Change_Request: { path: '/hr/change-requests' },
  // C2: thông báo việc tiếp nhận (nguồn EmployeeHiringTask) mở trang "Việc tiếp nhận của tôi".
  EmployeeHiringTask: { path: '/hr/hiring-tasks' },
  Employee_Hiring_Task: { path: '/hr/hiring-tasks' },
  Employee_Credential: { path: '/cer/credentials' },
  Document: { path: '/doc/documents' },
  Equipment: { path: '/ast/equipment' },
  Equipment_Disposal: { path: '/ast/equipment' },
  Equipment_Certificate: { path: '/eqc/certificates' },
  Email_Campaign: { path: '/eml/campaigns' },
  Training_Course: { path: '/trn/courses' },
  Training_Commitment: { path: '/trn/commitments' },
  Training_Repayment: { path: '/trn/commitments' },
  Attendance: { path: '/time/attendance' },
  Time_Clock_Device: { path: '/time/clocks' },
  Roster: { path: '/time/rosters' },
  Shift_Swap_Request: { path: '/time/swaps' },
  Leave_Request: { path: '/time/leaves' },
  Leave_Request_Cancellation: { path: '/time/leaves' },
  Payroll_Period: { path: '/pay/periods' },
  Salary_Policy: { path: '/pay/policies' },
  Budget: { path: '/fin/budgets' },
  Finance_Request: { path: '/fin/requests' },
  Purchase_Request: { path: '/pur/requests' },
  Purchase_Order: { path: '/pur/orders' },
  Stock_Count: { path: '/inv/counts' },
  Project: { path: '/prj/projects' },
  Corrective_Action: { path: '/rsk/actions' },
  Customer: { path: '/crm/customers' },
  Case: { path: '/case/cases' },
};

export function resourceHref(type: string, id: string): string | null {
  const page = RESOURCE_PAGES[type];
  return page ? `${page.path}?${page.param ?? 'open'}=${id}` : null;
}

export function ResourceLink({ type, id }: { type: string; id: string }) {
  const href = resourceHref(type, id);
  return href ? <Link to={href}>{shortId(id)}</Link> : <Typography.Text code>{shortId(id)}</Typography.Text>;
}
