/** Mã quyền máy chủ dùng để ẩn/hiện chức năng trên app (máy chủ vẫn kiểm tra quyền ở mọi API). */
export const P = {
  mobilePunch: { use: 'TIME.MobilePunch.Use', review: 'TIME.MobilePunch.Review' },
  shift: { read: 'TIME.ShiftAssignment.Read' },
  attendance: { read: 'TIME.Attendance.Read' },
  leave: { read: 'TIME.LeaveRequest.Read', create: 'TIME.LeaveRequest.Create', submit: 'TIME.LeaveRequest.Submit', cancel: 'TIME.LeaveRequest.Cancel' },
  shiftSwap: { create: 'TIME.ShiftSwap.Create' },
  booking: { create: 'AST.EquipmentBooking.Create' },
  equipment: { read: 'AST.Equipment.Read' },
  maintenance: { create: 'AST.MaintenanceRequest.Create' },
  document: { read: 'DOC.Document.Read' },
  workflowTask: { decide: 'SYS.WorkflowTask.Decide' },
  payslip: { read: 'PAY.Payslip.Read' },
} as const;
