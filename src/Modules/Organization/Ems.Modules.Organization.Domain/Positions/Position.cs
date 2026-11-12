using Ems.SharedKernel.Domain;

namespace Ems.Modules.Organization.Domain.Positions;

/// <summary>[Organization].[Position] – vị trí và định biên (FR-ORG-003, FR-ORG-004). Mỗi vị trí có đơn vị sở hữu.</summary>
public sealed class Position : CompanyEntity
{
    private static readonly StateMachine<OrganizationStatus> Transitions = OrganizationStatusRules.For("ORG_POSITION");

    private Position() { }

    public Guid DepartmentId { get; private set; }
    public string Code { get; private set; } = null!;
    public string Name { get; private set; } = null!;
    public int Headcount { get; private set; }
    public string? Description { get; private set; }
    public OrganizationStatus Status { get; private set; }

    public static Position Create(Guid companyId, Guid departmentId, string code, string name, int headcount, string? description)
    {
        var position = new Position { CompanyId = Guard.Required(companyId, "companyId"), Status = OrganizationStatus.Active };
        position.Update(departmentId, code, name, headcount, description);
        return position;
    }

    public void Update(Guid departmentId, string code, string name, int headcount, string? description)
    {
        DepartmentId = Guard.Required(departmentId, "departmentId");
        Code = Guard.Required(code, "code", 30);
        Name = Guard.Required(name, "name", 200);
        Headcount = Guard.NonNegative(headcount, "headcount");
        Description = Guard.Optional(description, "description");
    }

    public void ChangeStatus(OrganizationStatus status) => Status = Transitions.Move(Status, status);
}
