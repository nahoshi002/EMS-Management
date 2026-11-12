using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.Organization.Application.Abstractions;
using Ems.Modules.Organization.Contracts;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Organization.Application.Companies;

// FR-ORG-001. Công ty được tạo bằng script khởi tạo (roadmap GĐ 1); API chỉ đọc/sửa công ty của phiên.

[AllowAuthenticated]
public sealed record GetCurrentCompanyQuery : IQuery<CompanyDto>;

internal sealed class GetCurrentCompanyHandler(IOrganizationDbContext db) : IQueryHandler<GetCurrentCompanyQuery, CompanyDto>
{
    public async Task<Result<CompanyDto>> Handle(GetCurrentCompanyQuery query, CancellationToken cancellationToken)
    {
        var company = await db.Companies.AsNoTracking().Select(Mappings.CompanyProjection).FirstOrDefaultAsync(cancellationToken);
        return company is null ? CommonErrors.NotFound("Company") : company;
    }
}

[RequirePermission(OrganizationPermissions.Company.Update)]
public sealed record UpdateCurrentCompanyCommand(byte[] RowVersion, string Code, string Name, string TimeZone) : ICommand<CompanyDto>;

internal sealed class UpdateCurrentCompanyValidator : AbstractValidator<UpdateCurrentCompanyCommand>
{
    public UpdateCurrentCompanyValidator()
    {
        RuleFor(x => x.Code).RequiredText(30);
        RuleFor(x => x.Name).RequiredText(200);
        RuleFor(x => x.TimeZone).RequiredText(80);
    }
}

internal sealed class UpdateCurrentCompanyHandler(IOrganizationDbContext db) : ICommandHandler<UpdateCurrentCompanyCommand, CompanyDto>
{
    public async Task<Result<CompanyDto>> Handle(UpdateCurrentCompanyCommand command, CancellationToken cancellationToken)
    {
        var company = await db.Companies.FirstOrDefaultAsync(cancellationToken);
        if (company is null) return CommonErrors.NotFound("Company");

        var version = db.CheckAndTrackVersion(company, command.RowVersion);
        if (version.IsFailure) return version.Error;

        company.Update(command.Code, command.Name, command.TimeZone);
        await db.SaveChangesAsync(cancellationToken);
        return company.ToDto();
    }
}
