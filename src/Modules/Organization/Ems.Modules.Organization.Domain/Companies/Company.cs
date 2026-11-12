using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Time;

namespace Ems.Modules.Organization.Domain.Companies;

/// <summary>[Organization].[Company] – pháp nhân và phạm vi quản lý (FR-ORG-001, CL01).</summary>
public sealed class Company : AuditableEntity, ICompanyRoot
{
    private static readonly StateMachine<OrganizationStatus> Transitions = OrganizationStatusRules.For("ORG_COMPANY");

    private Company() { }

    public string Code { get; private set; } = null!;
    public string Name { get; private set; } = null!;
    public string TimeZone { get; private set; } = null!;
    public OrganizationStatus Status { get; private set; }

    public static Company Create(string code, string name, string timeZone)
    {
        var company = new Company { Status = OrganizationStatus.Active };
        company.Update(code, name, timeZone);
        return company;
    }

    public void Update(string code, string name, string timeZone)
    {
        Code = Guard.Required(code, "code", 30);
        Name = Guard.Required(name, "name", 200);
        var zone = Guard.Required(timeZone, "timeZone", 80);
        Guard.Against(!EmsTime.IsValidTimeZone(zone), OrganizationErrors.InvalidTimeZone);
        TimeZone = zone;
    }

    public void ChangeStatus(OrganizationStatus status) => Status = Transitions.Move(Status, status);
}
