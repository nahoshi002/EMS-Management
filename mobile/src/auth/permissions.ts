/** Mã quyền máy chủ dùng để ẩn/hiện chức năng trên app (máy chủ vẫn kiểm tra quyền ở mọi API). */
export const P = {
  mobilePunch: { use: 'TIME.MobilePunch.Use', review: 'TIME.MobilePunch.Review' },
  shift: { read: 'TIME.ShiftAssignment.Read' },
  attendance: { read: 'TIME.Attendance.Read' },
  attendanceAdjustment: { create: 'TIME.AttendanceAdjustment.Create', submit: 'TIME.AttendanceAdjustment.Submit' },
  roster: { read: 'TIME.Roster.Read' },
  timesheet: { read: 'PRJ.Timesheet.Read', record: 'PRJ.Timesheet.Record', approve: 'PRJ.Timesheet.Approve' },
  incident: { read: 'RSK.Incident.Read', report: 'RSK.Incident.Report' },
  delegation: { read: 'IAM.Delegation.Read', manage: 'IAM.Delegation.Manage' },
  leave: { read: 'TIME.LeaveRequest.Read', create: 'TIME.LeaveRequest.Create', submit: 'TIME.LeaveRequest.Submit', cancel: 'TIME.LeaveRequest.Cancel' },
  shiftSwap: { create: 'TIME.ShiftSwap.Create' },
  booking: { create: 'AST.EquipmentBooking.Create' },
  equipment: { read: 'AST.Equipment.Read' },
  maintenance: { create: 'AST.MaintenanceRequest.Create', process: 'AST.MaintenanceRequest.Process' },
  document: { read: 'DOC.Document.Read' },
  workflowTask: { decide: 'SYS.WorkflowTask.Decide' },
  payslip: { read: 'PAY.Payslip.Read' },
} as const;
