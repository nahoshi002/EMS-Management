using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.HumanResource.Domain;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.HumanResource.Application;

public interface IHumanResourceDbContext : IUnitOfWork
{
    DbSet<Employee> Employees { get; }
    DbSet<EmployeeAssignment> EmployeeAssignments { get; }
    DbSet<EmployeeContract> EmployeeContracts { get; }
    DbSet<EmployeeDecision> EmployeeDecisions { get; }
    DbSet<EmployeeEvaluation> EmployeeEvaluations { get; }
    DbSet<OffboardingTask> OffboardingTasks { get; }
    DbSet<CredentialType> CredentialTypes { get; }
    DbSet<EmployeeCredential> EmployeeCredentials { get; }
    DbSet<EmployeeCredentialVerification> EmployeeCredentialVerifications { get; }
    DbSet<EmployeeCredentialRenewal> EmployeeCredentialRenewals { get; }
    DbSet<PositionRequirement> PositionRequirements { get; }

    DbSet<EmployeeProbation> EmployeeProbations { get; }

    DbSet<OnboardingTask> OnboardingTasks { get; }

    DbSet<EmployeeChangeRequest> EmployeeChangeRequests { get; }
    DbSet<EmployeePhoto> EmployeePhotos { get; }
    DbSet<EmployeeIdentityCheck> EmployeeIdentityChecks { get; }
    DbSet<EmployeeBankAccount> EmployeeBankAccounts { get; }

    /// <summary>C2: việc tiếp nhận nhân viên mới (bảng mở rộng).</summary>
    DbSet<EmployeeHiringTask> EmployeeHiringTasks { get; }

    /// <summary>C3: đóng hồ sơ nghỉ việc (bảng mở rộng).</summary>
    DbSet<OffboardingClosure> OffboardingClosures { get; }
}

/// <summary>Mã quyền của HR (vai trò "Nhân sự" theo sổ 06).</summary>
public static class HumanResourcePermissions
{
    public static class Employee
    {
        [PermissionInfo("Xem hồ sơ nhân viên", "Mở danh sách, chi tiết hồ sơ nhân viên, phân công và yêu cầu đổi thông tin trong phạm vi (không gồm số định danh).")]
        public const string Read = "HR.Employee.Read";
        [PermissionInfo("Tạo hồ sơ nhân viên", "Tạo hồ sơ nhân viên nháp.")]
        public const string Create = "HR.Employee.Create";
        [PermissionInfo("Sửa hồ sơ nhân viên", "Sửa thông tin và đổi trạng thái hồ sơ nhân viên.")]
        public const string Update = "HR.Employee.Update";

        /// <summary>API-HR-05: trình phát hành hồ sơ (FR-HR-001). Duyệt do người được giao trong SYS Workflow quyết.</summary>
        [PermissionInfo("Trình duyệt hồ sơ nhân viên", "Trình hồ sơ nhân viên nháp vào quy trình duyệt.")]
        public const string Submit = "HR.Employee.Submit";

        /// <summary>API-HR-06 báo cáo nhân sự. Số liệu còn theo phạm vi HR.Employee.Read.</summary>
        [PermissionInfo("Xem báo cáo nhân sự", "Báo cáo định biên, biến động nhân sự trong phạm vi.")]
        public const string Report = "HR.Employee.Report";

        /// <summary>FR-IAM-005: xem/sửa Employee_Identity_Number. Không cấp mặc định cho ADMIN (BR-IAM-02).</summary>
        [PermissionInfo("Xem số định danh nhân viên", "Hiện số CCCD/định danh trong hồ sơ, danh sách và tệp xuất (mặc định bị che).", Sensitive = true)]
        public const string Identity = "HR.Employee.Identity";

        /// <summary>Bước 7 (2026-12-06, B8): xem đủ số tài khoản nhận lương. Không cấp mặc định cho ADMIN (AC12).</summary>
        [PermissionInfo("Xem số tài khoản nhận lương", "Hiện đủ số tài khoản ngân hàng nhận lương của nhân viên (mặc định chỉ hiện 4 số cuối).", Sensitive = true)]
        public const string BankAccount = "HR.Employee.BankAccount";
    }

    public static class EmployeeAssignment
    {
        [PermissionInfo("Quản lý phân công công tác", "Thêm và kết thúc phân công vị trí/đơn vị (chính, kiêm nhiệm) của nhân viên.")]
        public const string Manage = "HR.EmployeeAssignment.Manage";
    }

    /// <summary>FR-HR-003, API-HR-07 (chốt 2026-11-12): hợp đồng/phụ lục – trình SYS.</summary>
    public static class Contract
    {
        [PermissionInfo("Xem hợp đồng lao động", "Mở danh sách và chi tiết hợp đồng lao động trong phạm vi.")]
        public const string Read = "HR.EmployeeContract.Read";
        [PermissionInfo("Quản lý hợp đồng lao động", "Tạo, sửa và chấm dứt hợp đồng lao động.")]
        public const string Manage = "HR.EmployeeContract.Manage";
        [PermissionInfo("Trình duyệt hợp đồng lao động", "Trình hợp đồng nháp vào quy trình duyệt.")]
        public const string Submit = "HR.EmployeeContract.Submit";
    }

    /// <summary>FR-HR-002/006, SQ02: quyết định nhân sự; khen thưởng/kỷ luật là hồ sơ hạn chế – quyền riêng.</summary>
    public static class Decision
    {
        [PermissionInfo("Xem quyết định nhân sự", "Mở danh sách và chi tiết quyết định nhân sự thông thường trong phạm vi.")]
        public const string Read = "HR.EmployeeDecision.Read";
        [PermissionInfo("Quản lý quyết định nhân sự", "Tạo, sửa và hủy quyết định nhân sự nháp.")]
        public const string Manage = "HR.EmployeeDecision.Manage";
        [PermissionInfo("Trình duyệt quyết định nhân sự", "Trình quyết định nháp vào quy trình duyệt.")]
        public const string Submit = "HR.EmployeeDecision.Submit";
        [PermissionInfo("Xem quyết định khen thưởng / kỷ luật", "Xem các loại quyết định hạn chế (khen thưởng, kỷ luật) trong phạm vi.", Sensitive = true)]
        public const string ReadRestricted = "HR.EmployeeDecision.ReadRestricted";
    }

    /// <summary>FR-HR-005: nhân sự mở kỳ và giao người đánh giá; người được giao ghi và trình.</summary>
    public static class Evaluation
    {
        [PermissionInfo("Xem và ghi đánh giá nhân viên", "Xem đợt đánh giá, ghi và trình kết quả đánh giá được giao.")]
        public const string Read = "HR.EmployeeEvaluation.Read";
        [PermissionInfo("Quản lý đợt đánh giá", "Mở và hủy đợt đánh giá nhân viên.")]
        public const string Manage = "HR.EmployeeEvaluation.Manage";
    }

    /// <summary>FR-HR-007: checklist bàn giao nghỉ việc.</summary>
    public static class Offboarding
    {
        [PermissionInfo("Xem việc bàn giao nghỉ việc", "Xem danh sách việc bàn giao khi nghỉ việc và hoàn thành việc được giao.")]
        public const string Read = "HR.OffboardingTask.Read";
        [PermissionInfo("Quản lý việc bàn giao nghỉ việc", "Thêm việc bàn giao và miễn việc không cần làm.")]
        public const string Manage = "HR.OffboardingTask.Manage";
    }

    /// <summary>FR-HR-002 (chốt 2026-11-13): theo dõi thử việc và checklist tiếp nhận.</summary>
    public static class Probation
    {
        [PermissionInfo("Xem thử việc", "Xem đợt thử việc, việc tiếp nhận và hoàn thành việc tiếp nhận được giao.")]
        public const string Read = "HR.EmployeeProbation.Read";
        [PermissionInfo("Quản lý thử việc", "Mở, sửa, gia hạn, kết luận, hủy đợt thử việc; miễn việc tiếp nhận.")]
        public const string Manage = "HR.EmployeeProbation.Manage";
    }

    /// <summary>CER (cùng schema Human_Resource) – FR-CER-001..006, API-CER-01..06.</summary>
    public static class Credential
    {
        [PermissionInfo("Quản lý loại chứng chỉ", "Tạo và sửa danh mục loại chứng chỉ, bằng cấp.")]
        public const string TypeManage = "CER.CredentialType.Manage";
        [PermissionInfo("Xem chứng chỉ nhân viên", "Xem chứng chỉ, bằng cấp của nhân viên, danh mục loại và yêu cầu theo vị trí.")]
        public const string Read = "CER.EmployeeCredential.Read";

        /// <summary>Lập hồ sơ (nhân viên tự khai – phạm vi Self, hoặc nhân sự) và nộp xác minh (API-CER-05).</summary>
        [PermissionInfo("Khai báo chứng chỉ", "Thêm, sửa, gia hạn chứng chỉ và trình xác minh.")]
        public const string Create = "CER.EmployeeCredential.Create";

        /// <summary>FR-CER-003: xác minh – không tự xác minh hồ sơ do mình lập hoặc của chính mình.</summary>
        [PermissionInfo("Xác minh chứng chỉ", "Đối chiếu bản gốc và kết luận xác minh / từ chối chứng chỉ.")]
        public const string Verify = "CER.EmployeeCredential.Verify";

        [PermissionInfo("Quản lý yêu cầu chứng chỉ theo vị trí", "Tạo phiên bản yêu cầu chứng chỉ bắt buộc cho từng vị trí.")]
        public const string RequirementManage = "CER.PositionRequirement.Manage";

        /// <summary>API-CER-06 ma trận đáp ứng, danh sách sắp hết hạn.</summary>
        [PermissionInfo("Xem báo cáo năng lực", "Ma trận năng lực và danh sách chứng chỉ sắp hết hạn.")]
        public const string Report = "CER.Report.Read";
    }
}

internal sealed class HumanResourcePermissionProvider : IPermissionDefinitionProvider
{
    public IEnumerable<PermissionDefinition> GetDefinitions() =>
    [
        PermissionDefinition.FromCode(HumanResourcePermissions.Employee.Read),
        PermissionDefinition.FromCode(HumanResourcePermissions.Employee.Create),
        PermissionDefinition.FromCode(HumanResourcePermissions.Employee.Update),
        PermissionDefinition.FromCode(HumanResourcePermissions.Employee.Submit),
        PermissionDefinition.FromCode(HumanResourcePermissions.Employee.Report),
        PermissionDefinition.FromCode(HumanResourcePermissions.Employee.Identity, sensitiveField: "Employee_Identity_Number"),
        PermissionDefinition.FromCode(HumanResourcePermissions.Employee.BankAccount, sensitiveField: "Employee_Bank_Account_Number"),
        PermissionDefinition.FromCode(HumanResourcePermissions.EmployeeAssignment.Manage),
        .. new[]
        {
            HumanResourcePermissions.Contract.Read, HumanResourcePermissions.Contract.Manage, HumanResourcePermissions.Contract.Submit,
            HumanResourcePermissions.Decision.Read, HumanResourcePermissions.Decision.Manage, HumanResourcePermissions.Decision.Submit,
            HumanResourcePermissions.Decision.ReadRestricted, HumanResourcePermissions.Evaluation.Read, HumanResourcePermissions.Evaluation.Manage,
            HumanResourcePermissions.Offboarding.Read, HumanResourcePermissions.Offboarding.Manage, HumanResourcePermissions.Probation.Read,
            HumanResourcePermissions.Probation.Manage, HumanResourcePermissions.Credential.TypeManage,
            HumanResourcePermissions.Credential.Read, HumanResourcePermissions.Credential.Create, HumanResourcePermissions.Credential.Verify,
            HumanResourcePermissions.Credential.RequirementManage, HumanResourcePermissions.Credential.Report,
        }.Select(code => PermissionDefinition.FromCode(code)),
    ];
}
