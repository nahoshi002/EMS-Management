using Ems.Modules.Organization.Domain.Companies;
using Ems.Modules.Organization.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Organization.Infrastructure;

/// <summary>Khởi tạo công ty ban đầu (roadmap GĐ 1 "script khởi tạo công ty"). Chạy lại nhiều lần không tạo trùng.</summary>
public sealed class OrganizationBootstrapper(OrganizationDbContext db)
{
    public async Task<Guid> EnsureCompanyAsync(string code, string name, string timeZone, CancellationToken cancellationToken)
    {
        var existing = await db.Companies.IgnoreQueryFilters()
            .Where(c => c.Code == code).Select(c => (Guid?)c.Id).FirstOrDefaultAsync(cancellationToken);
        if (existing is { } id) return id;

        var company = Company.Create(code, name, timeZone);
        db.Companies.Add(company);
        await db.SaveChangesAsync(cancellationToken);
        return company.Id;
    }
}
