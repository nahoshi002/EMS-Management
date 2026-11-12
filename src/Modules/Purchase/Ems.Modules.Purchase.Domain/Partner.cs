using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Results;

namespace Ems.Modules.Purchase.Domain;

/// <summary>
/// Đối tác dùng chung (tổ chức hoặc cá nhân – sổ 06 "Partner"): FIN công nợ/thanh toán, CRM khách hàng tham chiếu.
/// <code>Active ⇄ Inactive</code> Ngừng giao dịch thay cho xóa (quy tắc 10). Phần mua sắm của PUR làm ở vòng sau (chốt 2026-11-11).
/// </summary>
public sealed partial class Partner
{
    public static Partner Create(Guid companyId, string code, string name, string type, string? taxNumber, string? email) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            Code = Guard.Required(code, "code", 30),
            Name = Guard.Required(name, "name", 300),
            Type = Guard.Required(type, "type", 30),
            TaxNumber = Guard.Optional(taxNumber, "taxNumber", 50),
            Email = Guard.Optional(email, "email", 320),
            Status = PartnerStatus.Active,
        };

    public bool IsActive => Status == PartnerStatus.Active;

    public void Update(string name, string type, string? taxNumber, string? email)
    {
        Name = Guard.Required(name, "name", 300);
        Type = Guard.Required(type, "type", 30);
        TaxNumber = Guard.Optional(taxNumber, "taxNumber", 50);
        Email = Guard.Optional(email, "email", 320);
    }

    public void Deactivate() => Status = PartnerStatus.Inactive;

    public void Activate() => Status = PartnerStatus.Active;
}
