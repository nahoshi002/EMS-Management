# Nạp dữ liệu mẫu NHỎ cho DB dev (LocalDB EMS_NAH_Management) qua API – chốt 2026-11-28.
# Chạy sau khi API Development khởi động trên DB trống (bootstrap đã tạo công ty NAH, tài khoản admin, vai trò ADMIN).
# Chỉ dùng Dev-Token (chỉ có ở Development) – không chứa mật khẩu hay khóa nào.
#
# Dữ liệu: 1 chi nhánh; 6 đơn vị (Ban Giám đốc → Khối Lâm sàng / Khối Hành chính → Khoa Nội, Khoa Ngoại, Phòng Tổ chức);
# 10 chức danh; ~15 nhân viên có tài khoản; 20 vai trò chuẩn sổ 06 gán theo chức danh; tài khoản E2E (toanquyen, xl8889, rm95984, nhap24467, an58450);
# 4 loại văn bản; quy trình duyệt 2 cấp (Trưởng khoa/phòng → Trưởng đơn vị cấp trên) cho mọi loại hồ sơ; admin có Công cụ quản trị mức 3.
param([string]$Api = 'http://localhost:5080')

$ErrorActionPreference = 'Stop'
$base = "$Api/api/v1"

function Call($method, $path, $body = $null, $token = $null, $ifMatch = $null) {
    $headers = @{}
    if ($token) { $headers['Authorization'] = "Bearer $token" }
    if ($ifMatch) { $headers['If-Match'] = $ifMatch }
    $params = @{ Method = $method; Uri = "$base$path"; Headers = $headers; UseBasicParsing = $true }
    # PowerShell 7 (pwsh – Linux/macOS, Codespaces): nhận cả phản hồi lỗi thay vì ném HttpResponseException, như nhánh catch của Windows PowerShell 5.1.
    if ($PSVersionTable.PSVersion.Major -ge 7) { $params['SkipHttpErrorCheck'] = $true }
    if ($null -ne $body) { $params['Body'] = [Text.Encoding]::UTF8.GetBytes((ConvertTo-Json $body -Depth 8)); $params['ContentType'] = 'application/json; charset=utf-8' }
    try {
        $r = Invoke-WebRequest @params
        $content = [Text.Encoding]::UTF8.GetString($r.RawContentStream.ToArray())
        return [pscustomobject]@{ Status = [int]$r.StatusCode; ETag = @($r.Headers['ETag'])[0]; Body = if ($content) { $content | ConvertFrom-Json } else { $null }; Raw = $content }
    } catch [System.Net.WebException] {
        $resp = $_.Exception.Response
        if ($null -eq $resp) { throw }
        $text = (New-Object IO.StreamReader($resp.GetResponseStream(), [Text.Encoding]::UTF8)).ReadToEnd()
        return [pscustomobject]@{ Status = [int]$resp.StatusCode; ETag = $null; Body = if ($text) { $text | ConvertFrom-Json } else { $null }; Raw = $text }
    }
}
function Must($r, $what) { if ($r.Status -ge 300) { throw "$what → $($r.Status) $($r.Raw)" }; $r.Body }
function Tag($dto) { "`"$($dto.rowVersion)`"" }
function Token($login) { (Must (Call POST '/Auth/Dev-Token' @{ companyCode = 'NAH'; loginName = $login }) "Dev-Token $login").accessToken }

$admin = Token 'admin'
$permissions = @(Must (Call GET '/Permission' $null $admin) 'permissions')
"Quyền trong hệ thống: $($permissions.Count)"

function NewRole($code, $name, [string[]]$codes, $token) {
    $role = Must (Call POST '/Role' @{ code = $code; name = $name } $token) "role $code"
    $detail = Call GET "/Role/$($role.id)" $null $token
    $items = @($permissions | Where-Object { $codes -contains $_.code } | ForEach-Object { @{ permissionId = $_.id; scopePolicy = 'Assignment' } })
    Must (Call PUT "/Role/$($role.id)/Permissions" @{ permissions = $items } $token $detail.ETag) "permissions $code" | Out-Null
    Write-Host "Vai trò $code – $($items.Count) quyền"
    return $role.id
}
function NewUser($login, $type, $employeeId, $roleIds, $token) {
    $user = Must (Call POST '/User' @{ loginName = $login; type = $type; employeeId = $employeeId; identitySubject = $null } $token) "user $login"
    foreach ($roleId in @($roleIds)) {
        if ($roleId) { Must (Call POST "/User/$($user.id)/Roles" @{ roleId = $roleId; scopeType = 'Company'; scopeId = $null; effectiveFrom = $null; effectiveTo = $null } $token) "role → $login" | Out-Null }
    }
    return $user
}

# ---------- 1. Tài khoản nạp dữ liệu (khóa lại ở cuối) + toàn quyền ----------
$allCodes = @($permissions | ForEach-Object { $_.code })
$fullRole = NewRole 'TOAN_QUYEN' 'Tài khoản thử - toàn bộ quyền (LocalDB)' $allCodes $admin
$seedUser = NewUser 'seed' 'Service' $null @($fullRole) $admin
$seed = Token 'seed'

function Employee($code, $name) {
    Must (Call POST '/Employee' @{ code = $code; name = $name; birthDate = $null; email = $null; phone = $null; identityNumber = $null; hireDate = '2020-01-01' } $seed) "employee $code"
}
$tq = Employee 'TQ0001' 'Người dùng toàn quyền'
$toanquyen = NewUser 'toanquyen' 'Employee' $tq.id @($fullRole) $admin
$tqToken = Token 'toanquyen'

# ---------- 2. Quy trình tạm cho đơn vị / nhân viên: seed trình, toanquyen duyệt ----------
function NewWorkflow($resourceType, $plan, $code, $name) {
    $def = Call POST '/Workflow_Definition' @{ code = $code; name = $name; resourceType = $resourceType } $seed
    if ($def.Status -ge 300) { Write-Host "  bỏ qua $resourceType ($($def.Body.detail))"; return $null }
    $ver = Must (Call POST "/Workflow_Definition/$($def.Body.id)/Versions" @{ definition = $plan; effectiveFrom = (Get-Date).AddMinutes(-5).ToString('o') } $seed) "version $resourceType"
    Must (Call POST "/Workflow_Version/$($ver.id)/Activate" $null $seed (Tag $ver)) "activate $resourceType" | Out-Null
    return $def.Body
}
$tempPlan = @{ forbidSelfFinalApproval = $true; steps = @(@{ code = 'NAP'; name = 'Nạp dữ liệu mẫu'; order = 1; approver = @{ type = 'Users'; userIds = @($toanquyen.id) } }) }
$tempDepartment = NewWorkflow 'Department' $tempPlan 'TAM-DON-VI' 'Tạm – nạp đơn vị'
$tempEmployee = NewWorkflow 'Employee' $tempPlan 'TAM-NHAN-VIEN' 'Tạm – nạp nhân viên'

function Approve($type, $id) {
    Must (Call POST "/$type/$id/Submit" $null $seed) "submit $type" | Out-Null
    for ($i = 0; $i -lt 10; $i++) {
        $tasks = @(Must (Call GET '/Workflow_Task?Status=Pending' $null $tqToken) 'tasks') | Where-Object { $_.resourceId -eq $id }
        foreach ($t in $tasks) { Must (Call POST "/Workflow_Task/$($t.task.id)/Decide" @{ decision = 'Approved'; reason = $null } $tqToken) "decide $type" | Out-Null; break }
        if ($tasks) { break }
        Start-Sleep -Milliseconds 300
    }
    for ($i = 0; $i -lt 40; $i++) { if ((Call GET "/$type/$id" $null $seed).Body.status -eq 'Active') { return }; Start-Sleep -Milliseconds 500 }
    throw "$type $id chưa Active (Worker có đang chạy?)"
}

# ---------- 3. Nhân viên (nháp) ----------
$people = [ordered]@{
    GD = Employee 'NV001' 'Nguyễn Văn Giám'; PGDCM = Employee 'NV002' 'Trần Thị Chuyên'; PGDHC = Employee 'NV003' 'Lê Văn Chính'
    TKNOI = Employee 'NV004' 'Phạm Thị Nội'; TKNGOAI = Employee 'NV005' 'Hoàng Văn Ngoại'; TPTC = Employee 'NV006' 'Vũ Thị Tổ'
    BSNOI = Employee 'NV007' 'Đỗ Văn Bình'; DDNOI = Employee 'NV008' 'Ngô Thị Dung'; BSNGOAI = Employee 'NV009' 'Bùi Văn Sơn'
    DDNGOAI = Employee 'NV58450' 'Đặng Thị An'; CVTC = Employee 'NV010' 'Mai Văn Cường'; CSKH = Employee 'NV011' 'Lý Thị Xuân'
    QLRR = Employee 'NV012' 'Phan Văn Minh'; PKNOI = Employee 'NV013' 'Trịnh Văn Phó'
}

# ---------- 4. Chi nhánh, đơn vị (cha trước con), chức danh, phân công ----------
$branch = Must (Call POST '/Branch' @{ code = 'CS1'; name = 'Cơ sở chính'; address = $null } $seed) 'branch'
function Unit($code, $name, $parent, $manager, $branchId) {
    $d = Must (Call POST '/Department' @{ code = $code; name = $name; branchId = $branchId; parentDepartmentId = $parent; effectiveFrom = '2020-01-01'; effectiveTo = $null; managerEmployeeId = $manager } $seed) "department $code"
    Approve 'Department' $d.id
    return $d.id
}
$bgd = Unit 'BGD' 'Ban Giám đốc' $null $people.GD.id $branch.id
$kls = Unit 'KLS' 'Khối Lâm sàng' $bgd $people.PGDCM.id $null
$khc = Unit 'KHC' 'Khối Hành chính' $bgd $people.PGDHC.id $null
$knoi = Unit 'KNOI' 'Khoa Nội' $kls $people.TKNOI.id $null
$kngoai = Unit 'KNGOAI' 'Khoa Ngoại' $kls $people.TKNGOAI.id $null
$ptc = Unit 'PTC' 'Phòng Tổ chức - Hành chính' $khc $people.TPTC.id $null
Must (Call PUT "/Branch/$($branch.id)/Manager" @{ employeeId = $people.GD.id } $seed) 'branch manager' | Out-Null
'Đơn vị: BGD → KLS (KNOI, KNGOAI), KHC (PTC)'

function Position($dept, $code, $name, $count) {
    (Must (Call POST '/Position' @{ departmentId = $dept; code = $code; name = $name; headcount = $count; description = $null } $seed) "position $code").id
}
$pos = @{
    GD = Position $bgd 'GD' 'Giám đốc' 1; PGD = Position $bgd 'PGD' 'Phó Giám đốc' 2
    TKNOI = Position $knoi 'TK-NOI' 'Trưởng khoa Nội' 1; BSNOI = Position $knoi 'BS-NOI' 'Bác sĩ Nội' 5; DDNOI = Position $knoi 'DD-NOI' 'Điều dưỡng Nội' 8
    TKNGOAI = Position $kngoai 'TK-NGOAI' 'Trưởng khoa Ngoại' 1; BSNGOAI = Position $kngoai 'BS-NGOAI' 'Bác sĩ Ngoại' 5; DDNGOAI = Position $kngoai 'DD-NGOAI' 'Điều dưỡng Ngoại' 8
    TPTC = Position $ptc 'TP-TC' 'Trưởng phòng Tổ chức' 1; CVTC = Position $ptc 'CV-TC' 'Chuyên viên Tổ chức' 6
    PKNOI = Position $knoi 'PK-NOI' 'Phó khoa Nội' 2
}
# Lãnh đạo theo chức danh (chốt 2026-11-28): Trưởng nhận bước duyệt theo cấp, Phó chỉ nhận khi trưởng vắng.
foreach ($l in @(@('GD', 'Head'), @('PGD', 'Deputy'), @('TKNOI', 'Head'), @('PKNOI', 'Deputy'), @('TKNGOAI', 'Head'), @('TPTC', 'Head'))) {
    Must (Call PUT "/Position/$($pos[$l[0]])/Leadership" @{ role = $l[1] } $seed) "leadership $($l[0])" | Out-Null
}
'Chức danh: 11 (Trưởng: GD, TK-NOI, TK-NGOAI, TP-TC; Phó: PGD, PK-NOI)'

$placement = @(
    @('GD', 'GD', $bgd), @('PGDCM', 'PGD', $bgd), @('PGDHC', 'PGD', $bgd), @('TKNOI', 'TKNOI', $knoi), @('TKNGOAI', 'TKNGOAI', $kngoai),
    @('TPTC', 'TPTC', $ptc), @('BSNOI', 'BSNOI', $knoi), @('DDNOI', 'DDNOI', $knoi), @('BSNGOAI', 'BSNGOAI', $kngoai),
    @('DDNGOAI', 'DDNGOAI', $kngoai), @('CVTC', 'CVTC', $ptc), @('CSKH', 'CVTC', $ptc), @('QLRR', 'CVTC', $ptc), @('PKNOI', 'PKNOI', $knoi)
)
foreach ($p in $placement) {
    Must (Call POST "/Employee/$($people[$p[0]].id)/Assignments" @{ positionId = $pos[$p[1]]; departmentId = $p[2]; isPrimary = $true; effectiveFrom = '2026-01-01'; effectiveTo = $null } $seed) "assign $($p[0])" | Out-Null
    Approve 'Employee' $people[$p[0]].id
}
Must (Call POST "/Employee/$($tq.id)/Assignments" @{ positionId = $pos.BSNOI; departmentId = $knoi; isPrimary = $true; effectiveFrom = '2026-01-01'; effectiveTo = $null } $seed) 'assign TQ' | Out-Null
Approve 'Employee' $tq.id
"Nhân viên: $($people.Count + 1) (đều Đang làm việc, có phân công chính)"

# ---------- 5. Vai trò và tài khoản ----------
# Bộ 20 vai trò chuẩn theo ma trận sổ 06 (chốt 2026-12-10, dữ liệu mẫu chuẩn chốt 2026-12-13). ADMIN do bootstrap tạo sẵn nên được bỏ qua.
$std = Must (Call POST '/Role_Template/Create_Standard_Roles' $null $seed) 'standard roles'
"Vai trò chuẩn: tạo $($std.created.Count) ($($std.created -join ', ')); bỏ qua $($std.skipped -join ', ')"
$roleId = @{}
foreach ($r in @((Must (Call GET '/Role?Page_Size=100' $null $seed) 'roles').items)) { $roleId[$r.code] = $r.id }
function Grant($userId, $code, $scopeType, $scopeId, $login) {
    Must (Call POST "/User/$userId/Roles" @{ roleId = $roleId[$code]; scopeType = $scopeType; scopeId = $scopeId; effectiveFrom = $null; effectiveTo = $null } $seed) "$code → $login" | Out-Null
}
# Gán theo chức danh. MAN (Quản lý đơn vị) tự thu về đơn vị chính của người dùng; APP (Người phê duyệt) của trưởng/phó khoa, phòng giới hạn trong đơn vị đó,
# của Ban Giám đốc là toàn công ty. EMP (Nhân viên) chỉ dữ liệu của chính mình.
$accounts = @(
    @('giamdoc', 'GD', @(@('EMP', 'Company', $null), @('LEAD', 'Company', $null), @('APP', 'Company', $null))),
    @('pgdcm', 'PGDCM', @(@('EMP', 'Company', $null), @('LEAD', 'Company', $null), @('APP', 'Company', $null))),
    @('pgdhc', 'PGDHC', @(@('EMP', 'Company', $null), @('LEAD', 'Company', $null), @('APP', 'Company', $null))),
    @('tknoi', 'TKNOI', @(@('EMP', 'Company', $null), @('MAN', 'Company', $null), @('APP', 'Department', $knoi))),
    @('pknoi', 'PKNOI', @(@('EMP', 'Company', $null), @('MAN', 'Company', $null), @('APP', 'Department', $knoi))),
    @('tkngoai', 'TKNGOAI', @(@('EMP', 'Company', $null), @('MAN', 'Company', $null), @('APP', 'Department', $kngoai))),
    @('tptc', 'TPTC', @(@('EMP', 'Company', $null), @('MAN', 'Company', $null), @('APP', 'Department', $ptc), @('HR', 'Company', $null))),
    @('cvtc', 'CVTC', @(@('EMP', 'Company', $null), @('HR', 'Company', $null))),
    @('bsnoi', 'BSNOI', @(,@('EMP', 'Company', $null))), @('ddnoi', 'DDNOI', @(,@('EMP', 'Company', $null))),
    @('bsngoai', 'BSNGOAI', @(,@('EMP', 'Company', $null))), @('an58450', 'DDNGOAI', @(,@('EMP', 'Company', $null)))
)
foreach ($a in $accounts) {
    $u = NewUser $a[0] 'Employee' $people[$a[1]].id @() $seed
    foreach ($g in $a[2]) { Grant $u.id $g[0] $g[1] $g[2] $a[0] }
}
'Tài khoản: giamdoc, pgdcm, pgdhc (EMP + LEAD + APP); tknoi, pknoi, tkngoai (EMP + MAN + APP khoa); tptc (+ HR); cvtc (EMP + HR); bsnoi, ddnoi, bsngoai, an58450 (EMP)'

# Tài khoản E2E (giữ đúng nhóm quyền cũ – web/e2e/helpers.ts).
$e2e = @{
    XL8889 = @('CASE.Case.Close','CASE.Case.Create','CASE.Case.Process','CASE.Case.Read','CASE.Case.ReadRestricted','CASE.Case.Receive','CASE.Case.Submit','CASE.CaseActivity.ReadInternal','CASE.Report.Read','CASE.SlaPolicy.Manage','CASE.SlaPolicy.Submit','CRM.CareTask.Manage','CRM.Contact.Manage','CRM.Customer.Create','CRM.Customer.Merge','CRM.Customer.Read','CRM.Customer.Submit','CRM.Customer.Update','CRM.Interaction.Record','CRM.Opportunity.Manage','CRM.PortalAccount.Manage','CRM.Report.Read','EML.EmailCampaign.Approve','EML.EmailCampaign.Cancel','EML.EmailCampaign.Create','EML.EmailCampaign.Read','EML.EmailCampaign.Report','EML.EmailCampaign.Schedule','EML.EmailCampaign.ShareExternal','EML.EmailCampaign.Submit','EML.EmailCampaign.TestSend','EML.EmailCampaign.Update','EML.EmailMessage.Read','EML.EmailMessage.Reconcile','EML.EmailTemplate.Manage','EML.EmailTemplate.Read','HR.Employee.Create','HR.Employee.Identity','HR.Employee.Read','HR.Employee.Report','HR.Employee.Submit','HR.Employee.Update','HR.EmployeeAssignment.Manage')
    RM95984 = @('AST.Equipment.Read','CASE.Case.Close','CASE.Case.Create','CASE.Case.Process','CASE.Case.Read','CASE.Case.ReadRestricted','CASE.Case.Receive','CASE.Case.Submit','CASE.CaseActivity.ReadInternal','CASE.Report.Read','CASE.SlaPolicy.Manage','CASE.SlaPolicy.Submit','DOC.Document.Create','DOC.Document.Read','DOC.Document.Update','HR.Employee.Create','HR.Employee.Identity','HR.Employee.Read','HR.Employee.Report','HR.Employee.Submit','HR.Employee.Update','HR.EmployeeAssignment.Manage','HR.EmployeeContract.Manage','HR.EmployeeContract.Read','HR.EmployeeContract.Submit','HR.EmployeeDecision.Manage','HR.EmployeeDecision.Read','HR.EmployeeDecision.ReadRestricted','HR.EmployeeDecision.Submit','HR.EmployeeEvaluation.Manage','HR.EmployeeEvaluation.Read','HR.OffboardingTask.Manage','HR.OffboardingTask.Read','ORG.Department.Read','PRJ.Project.Create','PRJ.Project.Manage','PRJ.Project.Read','PRJ.Project.Report','PRJ.Project.Submit','RSK.CorrectiveAction.Manage','RSK.CorrectiveAction.Read','RSK.CorrectiveAction.Submit','RSK.CorrectiveAction.Verify','RSK.Incident.Manage','RSK.Incident.Read','RSK.Incident.ReadRestricted','RSK.Incident.Report','RSK.Report.Read','RSK.Risk.Manage','RSK.Risk.Read','RSK.Risk.Submit','SYS.WorkflowDefinition.Read')
    NHAP24467 = @('HR.Employee.Create','HR.Employee.Read','SYS.ImportBatch.Create','SYS.ImportBatch.Read')
}
NewUser 'xl8889' 'Employee' $people.CSKH.id @((NewRole 'XL8889' 'E2E – CRM/CASE/EML' $e2e.XL8889 $seed)) $seed | Out-Null
NewUser 'rm95984' 'Employee' $people.QLRR.id @((NewRole 'RM95984' 'E2E – PRJ/RSK/CASE' $e2e.RM95984 $seed)) $seed | Out-Null
NewUser 'nhap24467' 'Service' $null @((NewRole 'NHAP24467' 'E2E – nhập nhân viên' $e2e.NHAP24467 $seed)) $seed | Out-Null
'Tài khoản E2E: xl8889, rm95984 (gắn nhân viên Phòng Tổ chức), nhap24467'

# Công cụ quản trị vượt quyền mức 3 cho admin (seed cấp – không tự cấp).
$override = NewRole 'QUAN_TRI_VUOT_QUYEN' 'Quản trị vượt quyền (mức 3)' @('SYS.Override.Edit') $seed
$adminUser = (Must (Call GET '/Me' $null $admin) 'me admin')
Must (Call POST "/User/$($adminUser.userId)/Roles" @{ roleId = $override; scopeType = 'Company'; scopeId = $null; effectiveFrom = $null; effectiveTo = $null } $seed) 'override → admin' | Out-Null
'admin: Công cụ quản trị mức 3'

# ---------- 6. Loại văn bản ----------
foreach ($d in @(@('QD', 'Quyết định', 'QĐ', $null), @('CV', 'Công văn', 'CV', 10), @('QT', 'Quy trình', 'QT', $null), @('TB', 'Thông báo', 'TB', 5))) {
    Must (Call POST '/Document_Type' @{ code = $d[0]; name = $d[1]; symbol = $d[2]; retentionYears = $d[3] } $seed) "doc type $($d[0])" | Out-Null
}
'Loại văn bản: QD, CV, QT, TB'

# ---------- 7. Quy trình duyệt 2 cấp cho mọi loại hồ sơ ----------
foreach ($t in @($tempDepartment, $tempEmployee)) {
    $now = @(Must (Call GET "/Workflow_Definition?Resource_Type=$($t.resourceType)" $null $seed) 'defs') | Where-Object { $_.id -eq $t.id }
    Must (Call POST "/Workflow_Definition/$($t.id)/Deactivate" $null $seed (Tag $now)) 'deactivate temp' | Out-Null
}
$levelPlan = @{ forbidSelfFinalApproval = $true; steps = @(
    @{ code = 'CAP_1'; name = 'Trưởng khoa/phòng'; order = 1; approver = @{ type = 'ManagerLevel'; level = 'Unit' } },
    @{ code = 'CAP_2'; name = 'Trưởng đơn vị cấp trên'; order = 2; approver = @{ type = 'ManagerLevel'; level = 'Parent' } }) }
# Văn bản: Quyết định (QD) phải lên cấp trên cả khi lãnh đạo trình; loại khác lãnh đạo trình thì duyệt luôn (chốt 2026-11-28).
$docPlan = @{ forbidSelfFinalApproval = $true; steps = @(
    @{ code = 'CAP_1'; name = 'Trưởng khoa/phòng'; order = 1; approver = @{ type = 'ManagerLevel'; level = 'Unit' } },
    @{ code = 'CAP_2'; name = 'Trưởng đơn vị cấp trên'; order = 2; categories = @('CV', 'QT', 'TB'); approver = @{ type = 'ManagerLevel'; level = 'Parent' } },
    @{ code = 'CAP_2_QD'; name = 'Cấp trên – Quyết định'; order = 2; categories = @('QD'); requiredForLeaders = $true; approver = @{ type = 'ManagerLevel'; level = 'Parent' } }) }
$types = @('Employee_Change_Request', 'Department', 'Employee', 'Document', 'Equipment', 'Equipment_Disposal', 'Equipment_Certificate', 'Employee_Contract',
    'Employee_Decision', 'Employee_Evaluation', 'Employee_Credential', 'Training_Course', 'Training_Enrollment', 'Email_Campaign', 'Attendance',
    'Attendance_Adjustment', 'Leave_Request', 'Leave_Request_Cancellation', 'Payroll_Period', 'Payroll_Adjustment', 'Salary_Policy', 'Budget',
    'Finance_Request', 'Purchase_Request', 'Purchase_Order', 'Supplier_Invoice', 'Stock_Count', 'Project', 'Project_Baseline', 'Project_Milestone',
    'Risk_Review', 'Corrective_Action', 'Customer', 'Case', 'SLA_Policy', 'Care_Program', 'Training_Commitment', 'Training_Repayment', 'Roster',
    'Shift_Swap_Request', 'Time_Clock_Device', 'Portal_Case', 'Workflow_Definition', 'Organization_Change_Plan')
$created = 0
foreach ($type in $types) {
    $code = ('QT-' + $type.Replace('_', '-')).ToUpperInvariant()
    if ($code.Length -gt 50) { $code = $code.Substring(0, 50) }
    $plan = if ($type -eq 'Document') { $docPlan } else { $levelPlan }
    if (NewWorkflow $type $plan $code "Duyệt theo cấp – $type") { $created++ }
}
"Quy trình 2 cấp (Trưởng khoa/phòng → Trưởng đơn vị cấp trên): $created loại hồ sơ"

# ---------- 8. Vài hồ sơ nghiệp vụ mẫu (E2E cần ít nhất một khách hàng đang hoạt động, một dự án, một rủi ro) ----------
function DecideAs($resourceId, [string[]]$logins) {
    foreach ($login in $logins) {
        $token = Token $login
        $task = $null
        for ($i = 0; $i -lt 10 -and -not $task; $i++) {
            $task = @(Must (Call GET '/Workflow_Task?Status=Pending' $null $token) "tasks $login") | Where-Object { $_.resourceId -eq $resourceId } | Select-Object -First 1
            if (-not $task) { Start-Sleep -Milliseconds 300 }
        }
        if (-not $task) { throw "Không thấy việc duyệt của $login cho $resourceId" }
        Must (Call POST "/Workflow_Task/$($task.task.id)/Decide" @{ decision = 'Approved'; reason = $null } $token) "decide $login" | Out-Null
    }
}
$crm = Token 'xl8889'
$customer = Must (Call POST '/Customer' @{ partnerId = $null; newPartner = @{ code = 'KH001'; name = 'Công ty TNHH Thiết bị Y tế Mẫu'; type = 'Organization'; taxNumber = $null; email = $null }; ownerEmployeeId = $people.CSKH.id; segment = $null; confirmDuplicate = $false } $crm) 'customer'
$customerRow = $customer.customer
if (-not $customerRow) { $customerRow = $customer }
Must (Call POST "/Customer/$($customerRow.id)/Submit" $null $crm (Tag $customerRow)) 'submit customer' | Out-Null
DecideAs $customerRow.id @('tptc', 'pgdhc') # Trưởng phòng Tổ chức → Trưởng khối Hành chính
for ($i = 0; $i -lt 40; $i++) { if ((Call GET "/Customer/$($customerRow.id)" $null $crm).Body.customer.status -eq 'Active') { break }; Start-Sleep -Milliseconds 500 }
'Khách hàng mẫu: KH001 (đã duyệt)'

$rm = Token 'rm95984'
$rmUser = (Must (Call GET '/Me' $null $rm) 'me rm').userId
Must (Call POST '/Project' @{ code = 'DA001'; name = 'Dự án mẫu – Chuẩn hóa quy trình khám'; ownerUserId = $rmUser; plan = @{
    objective = 'Chuẩn hóa quy trình tiếp nhận người bệnh'; scope = 'Khoa Nội, Khoa Ngoại'; deliverables = 'Quy trình đã ban hành'
    startDate = '2026-12-01'; endDate = '2027-03-31'; budgetAmount = $null; currencyCode = $null; changeReason = $null
    milestones = @(@{ milestoneId = $null; name = 'Ban hành quy trình'; dueDate = '2027-03-15' }) } } $rm) 'project' | Out-Null
Must (Call POST '/Risk' @{ code = 'RR001'; name = 'Rủi ro mẫu – Nhầm người bệnh'; ownerUserId = $rmUser; context = 'Tiếp nhận người bệnh'; cause = 'Thiếu đối chiếu định danh'; consequence = 'Sai sót điều trị' } $rm) 'risk' | Out-Null
'Dự án mẫu DA001, rủi ro mẫu RR001 (nháp)'

# ---------- 9. Khóa tài khoản nạp dữ liệu ----------
$seedNow = Must (Call GET "/User/$($seedUser.id)" $null $admin) 'seed user'
Must (Call POST "/User/$($seedUser.id)/Lock" @{ reason = 'Tài khoản nạp dữ liệu mẫu – khóa sau khi nạp' } $admin (Tag $seedNow)) 'lock seed' | Out-Null
'Đã khóa tài khoản seed. Xong.'
