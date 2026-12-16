using Ems.BuildingBlocks.Application;
using Ems.BuildingBlocks.Application.Exports;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Organization.Application.Abstractions;
using Ems.Modules.Organization.Application.Branches;
using Ems.Modules.Organization.Contracts;
using Ems.Modules.Organization.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.Modules.Organization.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddOrganizationApplication(this IServiceCollection services)
    {
        services.AddModuleApplication(typeof(DependencyInjection).Assembly);
        services.AddScoped<IOrganizationModuleApi, OrganizationModuleApi>();
        services.AddScoped<IWorkflowResourceProvider, Departments.DepartmentWorkflowResource>();
        services.AddScoped<IWorkflowOutcomeHandler, Departments.DepartmentWorkflowOutcome>();
        services.AddScoped<IResourceAccessProvider, Departments.DepartmentResourceAccess>();
        // C4 (chốt 2026-12-12, AC11): phương án thay đổi đơn vị đang có – duyệt qua SYS, áp dụng tới ngày hiệu lực.
        services.AddScoped<IResourceAccessProvider, Departments.OrganizationChangePlanResourceAccess>();
        services.AddScoped<Departments.OrganizationChangeRules>();
        services.AddScoped<Departments.OrganizationChangeApplier>();
        services.AddScoped<Departments.OrganizationChangeService>();
        services.AddScoped<Departments.OrganizationChangePlanWorkflow>();
        services.AddScoped<IWorkflowResourceProvider>(sp => sp.GetRequiredService<Departments.OrganizationChangePlanWorkflow>());
        services.AddScoped<IWorkflowOutcomeHandler>(sp => sp.GetRequiredService<Departments.OrganizationChangePlanWorkflow>());
        services.AddScoped<IExportHandler, DepartmentExportHandler>();
        services.AddScoped<IExportHandler, PositionExportHandler>();
        AddExports(services);
        return services;
    }

    /// <summary>
    /// Xuất danh sách xlsx (quyết định 2026-11-23): gọi lại chính truy vấn danh sách (cùng quyền, phạm vi, bộ lọc như màn hình). Tên bộ lọc = tham số API danh sách.
    /// </summary>
    private static void AddExports(IServiceCollection services)
    {
        // Bộ tra tên cho tệp xuất (mọi phân hệ dùng): "Mã – Tên".
        services.AddExportNameLookup<IOrganizationDbContext>(RefKinds.Company, async (db, ids, ct) =>
            await db.Companies.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name, ct));
        services.AddExportNameLookup<IOrganizationDbContext>(RefKinds.Branch, async (db, ids, ct) =>
            await db.Branches.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => $"{x.Code} – {x.Name}", ct));
        services.AddExportNameLookup<IOrganizationDbContext>(RefKinds.Department, async (db, ids, ct) =>
            await db.Departments.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => $"{x.Code} – {x.Name}", ct));
        services.AddExportNameLookup<IOrganizationDbContext>(RefKinds.Position, async (db, ids, ct) =>
            await db.Positions.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => $"{x.Code} – {x.Name}", ct));

        services.AddListExport<BranchDto>("Branch", OrganizationPermissions.Branch.Read, ["Search", "Status"],
            (f, page) =>
            {
                var status = f.Enum<OrganizationStatus>("Status");
                if (status.IsFailure) return status.Error;
                return ListExports.Paged(new ListBranchesQuery(page, f.Text("Search"), status.Value));
            },
            ListExports.Col<BranchDto>("Mã", r => r.Code),
            ListExports.Col<BranchDto>("Tên", r => r.Name),
            ListExports.Col<BranchDto>("Địa chỉ", r => r.Address),
            ListExports.Col<BranchDto>("Trạng thái", r => StatusLabels.Of(r.Status)));
    }
}
