using Ems.BuildingBlocks.Application;
using Ems.BuildingBlocks.Application.Exports;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.HumanResource.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.Modules.HumanResource.Application;

internal sealed class HumanResourceModuleApi(
    IHumanResourceDbContext db,
    IPermissionService permissions,
    Reports.HeadcountCalculator headcount,
    Personnel.PeopleDirectory people,
    Microsoft.Extensions.Options.IOptions<Personnel.PersonnelOptions> personnelOptions,
    Ems.Modules.Security.Contracts.ISecurityModuleApi security) : IHumanResourceModuleApi
{
    public async Task<IReadOnlyDictionary<Guid, EmployeeTermination>> GetTerminationsAsync(IReadOnlyCollection<Guid> employeeIds,
        CancellationToken cancellationToken = default)
    {
        var ids = employeeIds.Distinct().ToList();
        var types = personnelOptions.Value.DecisionTypes.Where(t => t.Termination).Select(t => t.Code).ToList();
        if (ids.Count == 0 || types.Count == 0) return new Dictionary<Guid, EmployeeTermination>();
        var decisions = await db.EmployeeDecisions.AsNoTracking()
            .Where(d => ids.Contains(d.EmployeeId) && d.Status == EmployeeDecisionStatus.Approved && types.Contains(d.Type))
            .ToListAsync(cancellationToken);
        return decisions.GroupBy(d => d.EmployeeId).ToDictionary(g => g.Key, g =>
        {
            var first = g.OrderBy(d => d.EffectiveDate).First();
            return new EmployeeTermination(first.EmployeeId, first.Id, first.Number, first.EffectiveDate);
        });
    }

    public async Task<IReadOnlyDictionary<Guid, PersonName>> GetUserDisplayNamesAsync(IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken = default) =>
        (await people.PeopleAsync(userIds, cancellationToken)).ToDictionary(p => p.Key, p => new PersonName(p.Key, p.Value.Name, p.Value.EmployeeId));

    public async Task<HeadcountSnapshot?> GetHeadcountAsync(DateOnly on, IReadOnlyCollection<Guid>? departmentIds = null,
        CancellationToken cancellationToken = default)
    {
        if (!await permissions.HasPermissionAsync(HumanResourcePermissions.Employee.Read, cancellationToken)) return null;
        var placements = await headcount.PlacementsAsync(on, cancellationToken);
        if (departmentIds is not null) placements = placements.Where(p => departmentIds.Contains(p.DepartmentId)).ToList();
        return Reports.HeadcountCalculator.Summarize(on, placements);
    }

    public Task<bool> EmployeeExistsAsync(Guid employeeId, CancellationToken cancellationToken = default) =>
        db.Employees.AnyAsync(e => e.Id == employeeId, cancellationToken);

    public Task<string?> GetIdentityNumberAsync(Guid employeeId, CancellationToken cancellationToken = default) =>
        db.Employees.AsNoTracking().Where(e => e.Id == employeeId).Select(e => e.IdentityNumber).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlySet<Guid>> GetExistingEmployeeIdsAsync(IReadOnlyCollection<Guid> employeeIds, CancellationToken cancellationToken = default)
    {
        if (employeeIds.Count == 0) return new HashSet<Guid>();
        var ids = employeeIds.Distinct().ToList();
        return (await db.Employees.AsNoTracking().Where(e => ids.Contains(e.Id)).Select(e => e.Id).ToListAsync(cancellationToken)).ToHashSet();
    }

    public Task<EmployeePlacement?> GetPrimaryPlacementAsync(Guid employeeId, DateOnly on, CancellationToken cancellationToken = default) =>
        db.EmployeeAssignments.AsNoTracking()
            .Where(a => a.EmployeeId == employeeId && a.IsPrimary && a.EffectiveFrom <= on && (a.EffectiveTo == null || a.EffectiveTo > on))
            .Select(a => new EmployeePlacement(a.EmployeeId, a.DepartmentId, a.PositionId, a.EffectiveFrom, a.EffectiveTo))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, EmployeePlacement>> GetPrimaryPlacementsAsync(IReadOnlyCollection<Guid> employeeIds, DateOnly on,
        CancellationToken cancellationToken = default)
    {
        if (employeeIds.Count == 0) return new Dictionary<Guid, EmployeePlacement>();
        var ids = employeeIds.Distinct().ToList();
        var rows = await db.EmployeeAssignments.AsNoTracking()
            .Where(a => ids.Contains(a.EmployeeId) && a.IsPrimary && a.EffectiveFrom <= on && (a.EffectiveTo == null || a.EffectiveTo > on))
            .Select(a => new EmployeePlacement(a.EmployeeId, a.DepartmentId, a.PositionId, a.EffectiveFrom, a.EffectiveTo))
            .ToListAsync(cancellationToken);
        return rows.GroupBy(r => r.EmployeeId).ToDictionary(g => g.Key, g => g.First());
    }

    public async Task<IReadOnlyDictionary<Guid, EmployeeSalaryAccount>> GetSalaryAccountsAsync(IReadOnlyCollection<Guid> employeeIds,
        CancellationToken cancellationToken = default)
    {
        var ids = employeeIds.Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<Guid, EmployeeSalaryAccount>();
        var accounts = await db.EmployeeBankAccounts.AsNoTracking()
            .Where(a => ids.Contains(a.EmployeeId) && a.Status == EmployeeBankAccountStatus.Active).ToListAsync(cancellationToken);
        return accounts.GroupBy(a => a.EmployeeId).ToDictionary(g => g.Key, g =>
        {
            var a = g.OrderByDescending(x => x.ActivatedAt).First();
            return new EmployeeSalaryAccount(a.EmployeeId, a.BankCode, a.Number, a.HolderName);
        });
    }

    public async Task<IReadOnlyList<EmployeeContact>> GetEmployeeContactsAsync(IReadOnlyCollection<Guid> employeeIds, DateOnly on,
        CancellationToken cancellationToken = default)
    {
        var assignments = db.EmployeeAssignments;
        return await db.Employees.AsNoTracking().Where(e => employeeIds.Contains(e.Id))
            .Select(e => new EmployeeContact(e.Id, e.Code, e.Name, e.Email, e.Status.ToString(),
                assignments.Where(a => a.EmployeeId == e.Id && a.IsPrimary && a.EffectiveFrom <= on && (a.EffectiveTo == null || a.EffectiveTo > on))
                    .Select(a => (Guid?)a.DepartmentId).FirstOrDefault()))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> FindEmployeeIdsAsync(string search, int take = 500, CancellationToken cancellationToken = default)
    {
        var s = search.Trim();
        if (s.Length == 0) return [];
        return await db.Employees.AsNoTracking().Where(e => e.Code.Contains(s) || e.Name.Contains(s))
            .OrderBy(e => e.Code).Select(e => e.Id).Take(take).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<EmployeeNameOption>> SearchEmployeeNamesAsync(string search, int take = 20, CancellationToken cancellationToken = default)
    {
        var s = search.Trim();
        if (s.Length == 0) return [];
        take = Math.Clamp(take, 1, 50);
        return await db.Employees.AsNoTracking()
            .Where(e => e.Status != Domain.EmployeeStatus.Inactive && (e.Code.Contains(s) || e.Name.Contains(s)))
            .OrderBy(e => e.Code).Take(take).Select(e => new EmployeeNameOption(e.Id, e.Code, e.Name)).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<string, Guid>> FindEmployeeIdsByCodesAsync(IReadOnlyCollection<string> codes,
        CancellationToken cancellationToken = default)
    {
        var trimmed = codes.Select(c => c.Trim()).Distinct().ToList();
        var rows = await db.Employees.AsNoTracking().Where(e => trimmed.Contains(e.Code)).Select(e => new { e.Code, e.Id }).ToListAsync(cancellationToken);
        return rows.ToDictionary(r => r.Code, r => r.Id, StringComparer.OrdinalIgnoreCase);
    }

    public Task<int> CountAssignedEmployeesAsync(Guid departmentId, DateOnly on, CancellationToken cancellationToken = default)
    {
        var current = db.Employees.Where(e => e.Status != Domain.EmployeeStatus.Inactive).Select(e => e.Id);
        return db.EmployeeAssignments.AsNoTracking()
            .Where(a => a.DepartmentId == departmentId && (a.EffectiveTo == null || a.EffectiveTo > on) && current.Contains(a.EmployeeId))
            .Select(a => a.EmployeeId).Distinct().CountAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> GetPrimaryEmployeeIdsAsync(Guid departmentId, DateOnly on, CancellationToken cancellationToken = default)
    {
        var active = db.Employees.Where(e => e.Status == Domain.EmployeeStatus.Active).Select(e => e.Id);
        return await db.EmployeeAssignments.AsNoTracking()
            .Where(a => a.DepartmentId == departmentId && a.IsPrimary && a.EffectiveFrom <= on && (a.EffectiveTo == null || a.EffectiveTo > on)
                        && active.Contains(a.EmployeeId))
            .Select(a => a.EmployeeId).Distinct().ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> GetPrimaryEmployeeIdsAsync(IReadOnlyCollection<Guid> departmentIds, DateOnly on,
        CancellationToken cancellationToken = default)
    {
        if (departmentIds.Count == 0) return [];
        var ids = departmentIds.Distinct().ToList();
        var active = db.Employees.Where(e => e.Status == Domain.EmployeeStatus.Active).Select(e => e.Id);
        return await db.EmployeeAssignments.AsNoTracking()
            .Where(a => ids.Contains(a.DepartmentId) && a.IsPrimary && a.EffectiveFrom <= on && (a.EffectiveTo == null || a.EffectiveTo > on)
                        && active.Contains(a.EmployeeId))
            .Select(a => a.EmployeeId).Distinct().ToListAsync(cancellationToken);
    }

    public async Task<PlacementTimeline> GetPrimaryPlacementTimelineAsync(IReadOnlyCollection<Guid> employeeIds, DateOnly from, DateOnly to,
        CancellationToken cancellationToken = default)
    {
        if (employeeIds.Count == 0) return new PlacementTimeline([]);
        var ids = employeeIds.Distinct().ToList();
        var rows = await db.EmployeeAssignments.AsNoTracking()
            .Where(a => ids.Contains(a.EmployeeId) && a.IsPrimary && a.EffectiveFrom <= to && (a.EffectiveTo == null || a.EffectiveTo > from))
            .Select(a => new EmployeePlacement(a.EmployeeId, a.DepartmentId, a.PositionId, a.EffectiveFrom, a.EffectiveTo))
            .ToListAsync(cancellationToken);
        return new PlacementTimeline(rows);
    }

    public async Task<IReadOnlySet<Guid>> GetDepartmentUserIdsAsync(IReadOnlyCollection<Guid> departmentIds, DateOnly on,
        CancellationToken cancellationToken = default)
    {
        if (departmentIds.Count == 0) return new HashSet<Guid>();
        var employees = await GetPrimaryEmployeeIdsAsync(departmentIds, on, cancellationToken);
        return (await security.GetActiveUserIdsByEmployeesAsync(employees, cancellationToken)).Values.ToHashSet();
    }

    public async Task<IReadOnlyList<Guid>> GetEmployeesInPositionsAsync(Guid departmentId, IReadOnlyCollection<Guid> positionIds, DateOnly on,
        CancellationToken cancellationToken = default)
    {
        if (positionIds.Count == 0) return [];
        var active = db.Employees.Where(e => e.Status == Domain.EmployeeStatus.Active).Select(e => e.Id);
        return await db.EmployeeAssignments.AsNoTracking()
            .Where(a => a.DepartmentId == departmentId && positionIds.Contains(a.PositionId) && a.EffectiveFrom <= on
                        && (a.EffectiveTo == null || a.EffectiveTo > on) && active.Contains(a.EmployeeId))
            .Select(a => a.EmployeeId).Distinct().ToListAsync(cancellationToken);
    }
}

public static class DependencyInjection
{
    public static IServiceCollection AddHumanResourceApplication(this IServiceCollection services)
    {
        services.AddScoped<Ems.BuildingBlocks.Application.Dashboard.IDashboardContributor, HumanResourceDashboard>();
        services.AddModuleApplication(typeof(DependencyInjection).Assembly);
        services.AddScoped<EmployeeAccess>();
        services.AddScoped<Reports.HeadcountCalculator>();
        services.AddScoped<IHumanResourceModuleApi, HumanResourceModuleApi>();
        services.AddScoped<IResourceAccessProvider, EmployeeResourceAccess>();
        services.AddScoped<BuildingBlocks.Application.Imports.IImportHandler, Employees.EmployeeImportHandler>();
        services.AddScoped<BuildingBlocks.Application.Exports.IExportHandler, Employees.EmployeeExportHandler>();
        services.AddScoped<BuildingBlocks.Application.Workflow.IWorkflowResourceProvider, Employees.EmployeeWorkflowResource>();
        services.AddScoped<BuildingBlocks.Application.Workflow.IWorkflowOutcomeHandler, Employees.EmployeeWorkflowOutcome>();

        // GĐ 3 – hợp đồng, quyết định, đánh giá, bàn giao (chốt 2026-11-12).
        services.AddOptions<Personnel.PersonnelOptions>();
        services.AddScoped<Personnel.PersonnelAccess>();
        services.AddScoped<Personnel.PeopleDirectory>();
        services.AddScoped<Personnel.DecisionReader>();
        services.AddScoped<Personnel.PersonnelLifecycleService>();
        services.AddScoped<Personnel.ContractWorkflow>();
        services.AddScoped<BuildingBlocks.Application.Workflow.IWorkflowResourceProvider>(sp => sp.GetRequiredService<Personnel.ContractWorkflow>());
        services.AddScoped<BuildingBlocks.Application.Workflow.IWorkflowOutcomeHandler>(sp => sp.GetRequiredService<Personnel.ContractWorkflow>());
        services.AddScoped<Personnel.DecisionWorkflow>();
        services.AddScoped<BuildingBlocks.Application.Workflow.IWorkflowResourceProvider>(sp => sp.GetRequiredService<Personnel.DecisionWorkflow>());
        services.AddScoped<BuildingBlocks.Application.Workflow.IWorkflowOutcomeHandler>(sp => sp.GetRequiredService<Personnel.DecisionWorkflow>());
        services.AddScoped<Personnel.EvaluationWorkflow>();
        services.AddScoped<BuildingBlocks.Application.Workflow.IWorkflowResourceProvider>(sp => sp.GetRequiredService<Personnel.EvaluationWorkflow>());
        services.AddScoped<BuildingBlocks.Application.Workflow.IWorkflowOutcomeHandler>(sp => sp.GetRequiredService<Personnel.EvaluationWorkflow>());

        // Thử việc + tiếp nhận (FR-HR-002 – chốt 2026-11-13).
        services.AddOptions<Personnel.ProbationReminderOptions>();
        services.AddScoped<Personnel.ProbationReader>();
        services.AddScoped<Personnel.ProbationService>();

        // C2/C3 (chốt 2026-12-12): việc tiếp nhận tự tạo khi duyệt; đóng hồ sơ nghỉ việc.
        services.AddScoped<Personnel.HiringTaskPlanner>();

        // Tự phục vụ – đề nghị sửa thông tin (FR-HR-008 – chốt 2026-11-13).
        services.AddScoped<Personnel.ChangeRequestWorkflow>();
        services.AddScoped<BuildingBlocks.Application.Workflow.IWorkflowResourceProvider>(sp => sp.GetRequiredService<Personnel.ChangeRequestWorkflow>());
        services.AddScoped<BuildingBlocks.Application.Workflow.IWorkflowOutcomeHandler>(sp => sp.GetRequiredService<Personnel.ChangeRequestWorkflow>());

        // CER (FR-CER-001..006).
        services.AddOptions<Credentials.CredentialReminderOptions>();
        services.AddScoped<Credentials.CredentialReminderService>();
        services.AddScoped<ICredentialModuleApi, Credentials.CredentialModuleApi>();

        // Nguồn liên kết đa loại (DOC bằng chứng/văn bản ký, SYS Workflow_Instance): tồn tại + quyền xem nhân viên theo mã quyền của loại hồ sơ.
        AddResource(services, Personnel.ContractWorkflow.Type, HumanResourcePermissions.Contract.Read,
            (db, id, ct) => db.EmployeeContracts.Where(x => x.Id == id).Select(x => (Guid?)x.EmployeeId).FirstOrDefaultAsync(ct));
        AddResource(services, Personnel.EvaluationWorkflow.Type, HumanResourcePermissions.Evaluation.Read,
            (db, id, ct) => db.EmployeeEvaluations.Where(x => x.Id == id).Select(x => (Guid?)x.EmployeeId).FirstOrDefaultAsync(ct));
        AddResource(services, "Offboarding_Task", HumanResourcePermissions.Offboarding.Read,
            (db, id, ct) => db.OffboardingTasks.Where(x => x.Id == id).Select(x => (Guid?)x.EmployeeId).FirstOrDefaultAsync(ct));
        AddResource(services, Personnel.ChangeRequestWorkflow.Type, HumanResourcePermissions.Employee.Read,
            (db, id, ct) => db.EmployeeChangeRequests.Where(x => x.Id == id).Select(x => (Guid?)x.EmployeeId).FirstOrDefaultAsync(ct));
        AddResource(services, "Employee_Probation", HumanResourcePermissions.Probation.Read,
            (db, id, ct) => db.EmployeeProbations.Where(x => x.Id == id).Select(x => (Guid?)x.EmployeeId).FirstOrDefaultAsync(ct));
        AddResource(services, "Onboarding_Task", HumanResourcePermissions.Probation.Read,
            (db, id, ct) => db.OnboardingTasks.Where(x => x.Id == id)
                .Join(db.EmployeeProbations, t => t.EmployeeProbationId, p => p.Id, (t, p) => (Guid?)p.EmployeeId).FirstOrDefaultAsync(ct));
        AddResource(services, "Employee_Hiring_Task", HumanResourcePermissions.Probation.Read,
            (db, id, ct) => db.EmployeeHiringTasks.Where(x => x.Id == id).Select(x => (Guid?)x.EmployeeId).FirstOrDefaultAsync(ct));
        AddResource(services, Credentials.CredentialHandlers.SourceType, HumanResourcePermissions.Credential.Read,
            (db, id, ct) => db.EmployeeCredentials.Where(x => x.Id == id).Select(x => (Guid?)x.EmployeeId).FirstOrDefaultAsync(ct));
        services.AddScoped<IResourceAccessProvider, Personnel.DecisionResourceAccess>();
        AddExports(services);
        return services;
    }

    /// <summary>
    /// Xuất danh sách xlsx (quyết định 2026-11-23): gọi lại chính truy vấn danh sách (cùng quyền, phạm vi, bộ lọc như màn hình). Tên bộ lọc = tham số API danh sách.
    /// Cột tham chiếu (nhân viên, loại bằng cấp) đổi sang tên qua bộ tra tên đăng ký dưới đây.
    /// </summary>
    private static void AddExports(IServiceCollection services)
    {
        // Bộ tra tên cho tệp xuất (mọi phân hệ dùng): "Mã – Tên".
        services.AddExportNameLookup<IHumanResourceDbContext>(RefKinds.Employee, async (db, ids, ct) =>
            await db.Employees.AsNoTracking().Where(e => ids.Contains(e.Id))
                .ToDictionaryAsync(e => e.Id, e => $"{e.Code} – {e.Name}", ct));
        services.AddExportNameLookup<IHumanResourceDbContext>(RefKinds.CredentialType, async (db, ids, ct) =>
            await db.CredentialTypes.AsNoTracking().Where(t => ids.Contains(t.Id))
                .ToDictionaryAsync(t => t.Id, t => $"{t.Code} – {t.Name}", ct));

        services.AddArrayExport<EmployeeProbationViewDto>("Employee_Probation", HumanResourcePermissions.Probation.Read,
            ["Status", "Employee_ID", "Ending_Within_Days", "Mine"],
            f =>
            {
                var status = f.Enum<EmployeeProbationStatus>("Status");
                if (status.IsFailure) return status.Error;
                var employee = f.Guid("Employee_ID");
                if (employee.IsFailure) return employee.Error;
                var ending = Int(f, "Ending_Within_Days");
                if (ending.IsFailure) return ending.Error;
                return ListExports.Array(new Personnel.ListProbationsQuery(status.Value, employee.Value, ending.Value, Flag(f, "Mine")));
            },
            ListExports.Col<EmployeeProbationViewDto>("Nhân viên", r => $"{r.EmployeeCode} – {r.EmployeeName}"),
            ListExports.Col<EmployeeProbationViewDto>("Người hướng dẫn",
                r => r.People.TryGetValue(r.Probation.MentorUserId, out var mentor) ? mentor : r.Probation.MentorUserId.ToString()),
            ListExports.Col<EmployeeProbationViewDto>("Bắt đầu", r => r.Probation.StartDate, CellKind.Date),
            ListExports.Col<EmployeeProbationViewDto>("Dự kiến kết thúc", r => r.Probation.PlannedEndDate, CellKind.Date),
            ListExports.Col<EmployeeProbationViewDto>("Còn (ngày)", r => r.Probation.Status == "Ongoing" ? r.DaysLeft : null, CellKind.Number),
            ListExports.Col<EmployeeProbationViewDto>("Việc còn mở", r => r.OpenTasks, CellKind.Number),
            ListExports.Col<EmployeeProbationViewDto>("Kết luận", r => r.Outcome switch { "Passed" => "Đạt", "Failed" => "Không đạt", var o => o }),
            ListExports.Col<EmployeeProbationViewDto>("Trạng thái", r => r.Probation.Status == "Failed" ? "Không đạt" : StatusLabels.Of(r.Probation.Status)));

        services.AddArrayExport<EmployeeEvaluationViewDto>("Employee_Evaluation", HumanResourcePermissions.Evaluation.Read, ["Employee_ID", "Mine"],
            f =>
            {
                var employee = f.Guid("Employee_ID");
                if (employee.IsFailure) return employee.Error;
                return ListExports.Array(new Personnel.ListEvaluationsQuery(employee.Value, Flag(f, "Mine")));
            },
            ListExports.Ref<EmployeeEvaluationViewDto>("Nhân viên", r => r.Evaluation.EmployeeId, RefKinds.Employee),
            ListExports.Col<EmployeeEvaluationViewDto>("Kỳ đánh giá", r => r.Evaluation.Period),
            ListExports.Col<EmployeeEvaluationViewDto>("Người đánh giá", r => r.EvaluatorName ?? r.Evaluation.EvaluatorUserId.ToString()),
            ListExports.Col<EmployeeEvaluationViewDto>("Trạng thái", r => StatusLabels.Of(r.Evaluation.Status)),
            ListExports.Col<EmployeeEvaluationViewDto>("Cập nhật lúc", r => r.Evaluation.UpdatedAt ?? r.Evaluation.CreatedAt, CellKind.DateTime));

        services.AddArrayExport<EmployeeChangeRequestViewDto>("Employee_Change_Request", HumanResourcePermissions.Employee.Read, ["Employee_ID", "Status"],
            f =>
            {
                var employee = f.Guid("Employee_ID");
                if (employee.IsFailure) return employee.Error;
                var status = f.Enum<EmployeeChangeRequestStatus>("Status");
                if (status.IsFailure) return status.Error;
                return ListExports.Array(new Personnel.ListChangeRequestsQuery(employee.Value, status.Value));
            },
            ListExports.Col<EmployeeChangeRequestViewDto>("Nhân viên", r => $"{r.EmployeeCode} – {r.EmployeeName}"),
            ListExports.Col<EmployeeChangeRequestViewDto>("Đề nghị sửa thông tin",
                r => string.Join("; ", r.Items.Select(i => $"{ChangeFieldLabel(i.Field)}: {i.OldValue} → {i.NewValue}"))),
            ListExports.Col<EmployeeChangeRequestViewDto>("Lý do", r => r.Request.Reason),
            ListExports.Col<EmployeeChangeRequestViewDto>("Chứng từ", r => r.EvidenceFileName ?? (r.NeedsEvidence ? "Cần chứng từ" : null)),
            ListExports.Col<EmployeeChangeRequestViewDto>("Trạng thái", r => StatusLabels.Of(r.Request.Status)),
            ListExports.Col<EmployeeChangeRequestViewDto>("Lập lúc", r => r.Request.CreatedAt, CellKind.DateTime));

        services.AddArrayExport<EmployeeCredentialDto>("Employee_Credential", HumanResourcePermissions.Credential.Read, ["Employee_ID", "Status", "Expired_Only"],
            f =>
            {
                var employee = f.Guid("Employee_ID");
                if (employee.IsFailure) return employee.Error;
                var status = f.Enum<EmployeeCredentialVerificationStatus>("Status");
                if (status.IsFailure) return status.Error;
                return ListExports.Array(new Credentials.ListCredentialsQuery(employee.Value, status.Value, Flag(f, "Expired_Only")));
            },
            ListExports.Ref<EmployeeCredentialDto>("Nhân viên", r => r.EmployeeId, RefKinds.Employee),
            ListExports.Ref<EmployeeCredentialDto>("Loại bằng cấp", r => r.CredentialTypeId, RefKinds.CredentialType),
            ListExports.Col<EmployeeCredentialDto>("Số", r => r.Number),
            ListExports.Col<EmployeeCredentialDto>("Nơi cấp", r => r.Issuer),
            ListExports.Col<EmployeeCredentialDto>("Hiệu lực từ", r => r.ValidFrom, CellKind.Date),
            ListExports.Col<EmployeeCredentialDto>("Hiệu lực đến", r => r.NoExpiry ? "Không thời hạn" : r.ValidTo, CellKind.Date),
            ListExports.Col<EmployeeCredentialDto>("Xác minh", r => StatusLabels.Of(r.VerificationStatus)));

        services.AddArrayExport<ExpiringCredentialDto>("Employee_Credential_Expiring", HumanResourcePermissions.Credential.Report, ["Days"],
            f =>
            {
                var days = Int(f, "Days");
                if (days.IsFailure) return days.Error;
                return ListExports.Array(new Credentials.ListExpiringCredentialsQuery(days.Value ?? 60));
            },
            ListExports.Col<ExpiringCredentialDto>("Nhân viên", r => r.EmployeeName),
            ListExports.Col<ExpiringCredentialDto>("Loại bằng cấp", r => r.CredentialTypeCode),
            ListExports.Col<ExpiringCredentialDto>("Hiệu lực đến", r => r.ValidTo, CellKind.Date),
            ListExports.Col<ExpiringCredentialDto>("Còn (ngày)", r => r.DaysLeft, CellKind.Number),
            ListExports.Col<ExpiringCredentialDto>("Đã gia hạn", r => r.Renewed),
            ListExports.Col<ExpiringCredentialDto>("Khóa học mở cùng loại", r => string.Join("; ", r.Courses.Select(c => $"{c.Code} · {c.Name}"))));

        services.AddArrayExport<CredentialTypeDto>("Credential_Type", HumanResourcePermissions.Credential.Read, [],
            _ => ListExports.Array(new Credentials.ListCredentialTypesQuery()),
            ListExports.Col<CredentialTypeDto>("Mã", r => r.Code),
            ListExports.Col<CredentialTypeDto>("Tên", r => r.Name),
            ListExports.Col<CredentialTypeDto>("Bắt buộc có hạn", r => r.ExpiryRequired),
            ListExports.Col<CredentialTypeDto>("Trạng thái", r => StatusLabels.Of(r.Status)));
    }

    // Cùng nhãn với vi.self.fields trên web.
    private static string ChangeFieldLabel(string field) => field switch
    {
        "Name" => "Họ tên",
        "BirthDate" => "Ngày sinh",
        "Email" => "Email",
        "Phone" => "Điện thoại",
        "IdentityNumber" => "Số CCCD",
        _ => field,
    };

    private static bool Flag(ExportFilters f, string name) => bool.TryParse(f.Text(name), out var b) && b;

    private static SharedKernel.Results.Result<int?> Int(ExportFilters f, string name) =>
        f.Text(name) is not { } s ? SharedKernel.Results.Result.Success<int?>(null)
        : int.TryParse(s, out var n) && n >= 0 ? SharedKernel.Results.Result.Success<int?>(n)
        : SharedKernel.Results.Result.Failure<int?>(SharedKernel.Results.Error.Validation("EXPORT_FILTER_INVALID", Texts.F("Tham số {0} phải là số nguyên không âm.", name),
            new Dictionary<string, string[]> { [name] = [Texts.F("{0} phải là số nguyên không âm.", name)] }));

    private static void AddResource(IServiceCollection services, string type, string permission,
        Func<IHumanResourceDbContext, Guid, CancellationToken, Task<Guid?>> employeeOf) =>
        services.AddScoped<IResourceAccessProvider>(sp => new Personnel.PersonnelResourceAccess(type, permission, employeeOf,
            sp.GetRequiredService<IHumanResourceDbContext>(), sp.GetRequiredService<Personnel.PersonnelAccess>()));
}
