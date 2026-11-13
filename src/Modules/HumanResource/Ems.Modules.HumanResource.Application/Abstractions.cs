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
}

/// <summary>Mã quyền của HR (vai trò "Nhân sự" theo sổ 06).</summary>
public static class HumanResourcePermissions
{
    public static class Employee
    {
        public const string Read = "HR.Employee.Read";
        public const string Create = "HR.Employee.Create";
        public const string Update = "HR.Employee.Update";

        /// <summary>API-HR-05: trình phát hành hồ sơ (FR-HR-001). Duyệt do người được giao trong SYS Workflow quyết.</summary>
        public const string Submit = "HR.Employee.Submit";

        /// <summary>API-HR-06 báo cáo nhân sự. Số liệu còn theo phạm vi HR.Employee.Read.</summary>
        public const string Report = "HR.Employee.Report";

        /// <summary>FR-IAM-005: xem/sửa Employee_Identity_Number. Không cấp mặc định cho ADMIN (BR-IAM-02).</summary>
        public const string Identity = "HR.Employee.Identity";
    }

    public static class EmployeeAssignment
    {
        public const string Manage = "HR.EmployeeAssignment.Manage";
    }

    /// <summary>FR-HR-003, API-HR-07 (chốt 2026-11-12): hợp đồng/phụ lục – trình SYS.</summary>
    public static class Contract
    {
        public const string Read = "HR.EmployeeContract.Read";
        public const string Manage = "HR.EmployeeContract.Manage";
        public const string Submit = "HR.EmployeeContract.Submit";
    }

    /// <summary>FR-HR-002/006, SQ02: quyết định nhân sự; khen thưởng/kỷ luật là hồ sơ hạn chế – quyền riêng.</summary>
    public static class Decision
    {
        public const string Read = "HR.EmployeeDecision.Read";
        public const string Manage = "HR.EmployeeDecision.Manage";
        public const string Submit = "HR.EmployeeDecision.Submit";
        public const string ReadRestricted = "HR.EmployeeDecision.ReadRestricted";
    }

    /// <summary>FR-HR-005: nhân sự mở kỳ và giao người đánh giá; người được giao ghi và trình.</summary>
    public static class Evaluation
    {
        public const string Read = "HR.EmployeeEvaluation.Read";
        public const string Manage = "HR.EmployeeEvaluation.Manage";
    }

    /// <summary>FR-HR-007: checklist bàn giao nghỉ việc.</summary>
    public static class Offboarding
    {
        public const string Read = "HR.OffboardingTask.Read";
        public const string Manage = "HR.OffboardingTask.Manage";
    }

    /// <summary>FR-HR-002 (chốt 2026-11-13): theo dõi thử việc và checklist tiếp nhận.</summary>
    public static class Probation
    {
        public const string Read = "HR.EmployeeProbation.Read";
        public const string Manage = "HR.EmployeeProbation.Manage";
    }

    /// <summary>CER (cùng schema Human_Resource) – FR-CER-001..006, API-CER-01..06.</summary>
    public static class Credential
    {
        public const string TypeManage = "CER.CredentialType.Manage";
        public const string Read = "CER.EmployeeCredential.Read";

        /// <summary>Lập hồ sơ (nhân viên tự khai – phạm vi Self, hoặc nhân sự) và nộp xác minh (API-CER-05).</summary>
        public const string Create = "CER.EmployeeCredential.Create";

        /// <summary>FR-CER-003: xác minh – không tự xác minh hồ sơ do mình lập hoặc của chính mình.</summary>
        public const string Verify = "CER.EmployeeCredential.Verify";

        public const string RequirementManage = "CER.PositionRequirement.Manage";

        /// <summary>API-CER-06 ma trận đáp ứng, danh sách sắp hết hạn.</summary>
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
