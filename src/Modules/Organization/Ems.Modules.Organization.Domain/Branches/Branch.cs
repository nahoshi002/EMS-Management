using Ems.SharedKernel.Domain;

namespace Ems.Modules.Organization.Domain.Branches;

/// <summary>[Organization].[Branch] – chi nhánh và địa điểm (FR-ORG-001).</summary>
public sealed class Branch : CompanyEntity
{
    private static readonly StateMachine<OrganizationStatus> Transitions = OrganizationStatusRules.For("ORG_BRANCH");

    private Branch() { }

    public string Code { get; private set; } = null!;
    public string Name { get; private set; } = null!;
    public string? Address { get; private set; }
    public OrganizationStatus Status { get; private set; }

    public static Branch Create(Guid companyId, string code, string name, string? address)
    {
        var branch = new Branch { CompanyId = Guard.Required(companyId, "companyId"), Status = OrganizationStatus.Active };
        branch.Update(code, name, address);
        return branch;
    }

    public void Update(string code, string name, string? address)
    {
        Code = Guard.Required(code, "code", 30);
        Name = Guard.Required(name, "name", 200);
        Address = Guard.Optional(address, "address", 500);
    }

    /// <summary>Ngừng dùng thay cho xóa (BR-DATA-03).</summary>
    public void ChangeStatus(OrganizationStatus status) => Status = Transitions.Move(Status, status);
}
