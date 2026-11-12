/** Mã quyền dùng ở giao diện – trùng với hằng số quyền phía API (OrganizationPermissions, SecurityPermissions…). */
export const P = {
  branch: { read: 'ORG.Branch.Read', create: 'ORG.Branch.Create', update: 'ORG.Branch.Update' },
  department: {
    read: 'ORG.Department.Read',
    create: 'ORG.Department.Create',
    update: 'ORG.Department.Update',
    submit: 'ORG.Department.Submit',
  },
  position: { read: 'ORG.Position.Read', create: 'ORG.Position.Create', update: 'ORG.Position.Update' },
  employee: {
    read: 'HR.Employee.Read',
    create: 'HR.Employee.Create',
    update: 'HR.Employee.Update',
    submit: 'HR.Employee.Submit',
    /** FR-IAM-005: xem/sửa số định danh – không cấp mặc định cho ADMIN (BR-IAM-02). */
    identity: 'HR.Employee.Identity',
  },
  /** Xem phân công theo HR.Employee.Read; thêm/kết thúc cần HR.EmployeeAssignment.Manage. */
  assignment: { manage: 'HR.EmployeeAssignment.Manage' },
  user: { read: 'IAM.User.Read', create: 'IAM.User.Create', update: 'IAM.User.Update', lock: 'IAM.User.Lock' },
  userRole: { read: 'IAM.UserRole.Read', assign: 'IAM.UserRole.Assign' },
  role: { read: 'IAM.Role.Read', create: 'IAM.Role.Create', update: 'IAM.Role.Update' },
  permission: { read: 'IAM.Permission.Read' },
  document: {
    read: 'DOC.Document.Read',
    create: 'DOC.Document.Create',
    update: 'DOC.Document.Update',
    submit: 'DOC.Document.Submit',
    sign: 'DOC.Document.Sign',
    publish: 'DOC.Document.Publish',
    archive: 'DOC.Document.Archive',
    download: 'DOC.Document.Download',
  },
  workflowTask: { decide: 'SYS.WorkflowTask.Decide' },
  workflowInstance: { read: 'SYS.WorkflowInstance.Read' },
} as const;
