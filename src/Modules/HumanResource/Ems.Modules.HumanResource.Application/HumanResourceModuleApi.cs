using Ems.BuildingBlocks.Application;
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
    Microsoft.Extensions.Options.IOptions<Personnel.PersonnelOptions> personnelOptions) : IHumanResourceModuleApi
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

    public Task<EmployeePlacement?> GetPrimaryPlacementAsync(Guid employeeId, DateOnly on, CancellationToken cancellationToken = default) =>
        db.EmployeeAssignments.AsNoTracking()
            .Where(a => a.EmployeeId == employeeId && a.IsPrimary && a.EffectiveFrom <= on && (a.EffectiveTo == null || a.EffectiveTo > on))
            .Select(a => new EmployeePlacement(a.EmployeeId, a.DepartmentId, a.PositionId, a.EffectiveFrom, a.EffectiveTo))
            .FirstOrDefaultAsync(cancellationToken);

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

    public async Task<IReadOnlyDictionary<string, Guid>> FindEmployeeIdsByCodesAsync(IReadOnlyCollection<string> codes,
        CancellationToken cancellationToken = default)
    {
        var trimmed = codes.Select(c => c.Trim()).Distinct().ToList();
        var rows = await db.Employees.AsNoTracking().Where(e => trimmed.Contains(e.Code)).Select(e => new { e.Code, e.Id }).ToListAsync(cancellationToken);
        return rows.ToDictionary(r => r.Code, r => r.Id, StringComparer.OrdinalIgnoreCase);
    }

    public async Task<IReadOnlyList<Guid>> GetPrimaryEmployeeIdsAsync(Guid departmentId, DateOnly on, CancellationToken cancellationToken = default)
    {
        var active = db.Employees.Where(e => e.Status == Domain.EmployeeStatus.Active).Select(e => e.Id);
        return await db.EmployeeAssignments.AsNoTracking()
            .Where(a => a.DepartmentId == departmentId && a.IsPrimary && a.EffectiveFrom <= on && (a.EffectiveTo == null || a.EffectiveTo > on)
                        && active.Contains(a.EmployeeId))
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
        AddResource(services, Credentials.CredentialHandlers.SourceType, HumanResourcePermissions.Credential.Read,
            (db, id, ct) => db.EmployeeCredentials.Where(x => x.Id == id).Select(x => (Guid?)x.EmployeeId).FirstOrDefaultAsync(ct));
        services.AddScoped<IResourceAccessProvider, Personnel.DecisionResourceAccess>();
        return services;
    }

    private static void AddResource(IServiceCollection services, string type, string permission,
        Func<IHumanResourceDbContext, Guid, CancellationToken, Task<Guid?>> employeeOf) =>
        services.AddScoped<IResourceAccessProvider>(sp => new Personnel.PersonnelResourceAccess(type, permission, employeeOf,
            sp.GetRequiredService<IHumanResourceDbContext>(), sp.GetRequiredService<Personnel.PersonnelAccess>()));
}
