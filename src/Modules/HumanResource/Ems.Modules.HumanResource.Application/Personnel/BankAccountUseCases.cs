using Ems.BuildingBlocks.Application.Banking;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.HumanResource.Domain;
using Ems.SharedKernel.Banking;
using Ems.SharedKernel.Localization;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.HumanResource.Application.Personnel;

// Tài khoản nhận lương (kế hoạch bước 7 – chủ dự án chốt 2026-12-06, ca B1–B3, B8, G9): nhân viên khai → hệ thống tra tên chủ tài khoản qua ngân hàng (nếu đã cấu hình
// kết nối; gọi ngoài transaction) → lập đề nghị sửa thông tin (FR-HR-008) cần chứng từ → Nhân sự duyệt → tài khoản mới Active, tài khoản cũ Inactive.

/// <summary>Ngân hàng trong danh mục + tình trạng kết nối API (không có khóa).</summary>
public sealed record BankView(string Code, string Name, string ShortName, string Bin, string ConnectionMode, bool CanInquireName, bool CanSubmit, string? Problem);

/// <param name="Number">Số tài khoản – che (chỉ 4 số cuối) khi người xem không phải chủ tài khoản và không có HR.Employee.BankAccount.</param>
/// <param name="NameMatches">Tên chủ TK khai trùng họ tên nhân viên (bỏ dấu) – false là cảnh báo, không chặn (B1).</param>
public sealed record EmployeeBankAccountViewDto(Guid Id, Guid ChangeRequestId, Guid EmployeeId, string BankCode, string BankName, string Number, bool Masked,
    string HolderName, bool NameMatches, string NameCheck, string? BankHolderName, string Status, DateTimeOffset CreatedAt, DateTimeOffset? ActivatedAt,
    DateTimeOffset? DeactivatedAt);

[AllowAuthenticated]
public sealed record ListBanksQuery : IQuery<IReadOnlyList<BankView>>;

/// <summary>Nhân viên khai tài khoản nhận lương mới – lập đề nghị nháp (cần tải chứng từ rồi trình).</summary>
[AllowAuthenticated]
public sealed record SubmitBankAccountCommand(string BankCode, string AccountNumber, string HolderName, string? Reason) : ICommand<EmployeeBankAccountViewDto>;

[AllowAuthenticated]
public sealed record GetMyBankAccountsQuery : IQuery<IReadOnlyList<EmployeeBankAccountViewDto>>;

/// <summary>Tài khoản nhận lương của một nhân viên (Nhân sự – HR.Employee.Read trong phạm vi).</summary>
[RequirePermission(HumanResourcePermissions.Employee.Read)]
public sealed record ListEmployeeBankAccountsQuery(Guid EmployeeId) : IQuery<IReadOnlyList<EmployeeBankAccountViewDto>>;

/// <summary>Tài khoản đi kèm một đề nghị (chính nhân viên hoặc người xem được nhân viên – để người duyệt đối chiếu).</summary>
[AllowAuthenticated]
public sealed record GetChangeRequestBankAccountQuery(Guid ChangeRequestId) : IQuery<EmployeeBankAccountViewDto>;

internal sealed class BankAccountHandlers(IHumanResourceDbContext db, PersonnelAccess access, IBankGateway banks, IScopeDenials denials) :
    IQueryHandler<ListBanksQuery, IReadOnlyList<BankView>>,
    ICommandHandler<SubmitBankAccountCommand, EmployeeBankAccountViewDto>,
    IQueryHandler<GetMyBankAccountsQuery, IReadOnlyList<EmployeeBankAccountViewDto>>,
    IQueryHandler<ListEmployeeBankAccountsQuery, IReadOnlyList<EmployeeBankAccountViewDto>>,
    IQueryHandler<GetChangeRequestBankAccountQuery, EmployeeBankAccountViewDto>
{
    public Task<Result<IReadOnlyList<BankView>>> Handle(ListBanksQuery query, CancellationToken cancellationToken)
    {
        var items = BankCatalog.All.Select(b =>
        {
            var status = banks.Status(b.Code);
            return new BankView(b.Code, b.Name, b.ShortName, b.Bin, status.Mode, status.CanInquireName, status.CanSubmit, status.Problem);
        }).ToList();
        return Task.FromResult(Result.Success<IReadOnlyList<BankView>>(items));
    }

    public async Task<Result<EmployeeBankAccountViewDto>> Handle(SubmitBankAccountCommand command, CancellationToken cancellationToken)
    {
        // Luôn theo tài khoản gắn nhân viên – không khai tài khoản thay người khác.
        if (await access.MyEmployeeAsync(cancellationToken) is not { } me) return ChangeRequestErrors.NoLinkedEmployee;
        if (BankCatalog.Find(command.BankCode) is null) return BankAccountErrors.BankNotInCatalog; // B2
        var number = command.AccountNumber?.Trim() ?? "";
        if (number.Length is < 6 or > 19 || !number.All(char.IsAsciiDigit)) return BankAccountErrors.NumberInvalid;
        if (BankText.Normalize(command.HolderName).Length == 0) return BankAccountErrors.HolderRequired;
        if (await db.EmployeeChangeRequests.AnyAsync(r => r.EmployeeId == me && (r.Status == EmployeeChangeRequestStatus.Draft
                                                                                 || r.Status == EmployeeChangeRequestStatus.Pending_Approval), cancellationToken))
            return ChangeRequestErrors.OtherPending;

        // G9: tra tên qua ngân hàng TRƯỚC khi ghi CSDL (không gọi hệ thống ngoài trong transaction – quy tắc 8); kết quả chỉ để cảnh báo.
        var inquiry = await banks.InquireNameAsync(command.BankCode, number, cancellationToken);
        var check = FromInquiry(inquiry, command.HolderName);

        var employee = await db.Employees.AsNoTracking().FirstAsync(e => e.Id == me, cancellationToken);
        var current = await db.EmployeeBankAccounts.AsNoTracking()
            .FirstOrDefaultAsync(a => a.EmployeeId == me && a.Status == EmployeeBankAccountStatus.Active, cancellationToken);
        var reason = string.IsNullOrWhiteSpace(command.Reason) ? Texts.T("Khai tài khoản nhận lương.") : command.Reason.Trim();
        var request = EmployeeChangeRequest.CreateBankAccount(access.CompanyId, me, current?.Display,
            EmployeeBankAccount.DisplayOf(command.BankCode, number, command.HolderName), reason);
        db.EmployeeChangeRequests.Add(request); // EF sinh khóa khi Add
        var account = EmployeeBankAccount.Create(access.CompanyId, me, request.Id, command.BankCode, number, command.HolderName, employee.Name, check);
        db.EmployeeBankAccounts.Add(account);
        await db.SaveChangesAsync(cancellationToken);
        return View(account, masked: false);
    }

    public async Task<Result<IReadOnlyList<EmployeeBankAccountViewDto>>> Handle(GetMyBankAccountsQuery query, CancellationToken cancellationToken)
    {
        if (await access.MyEmployeeAsync(cancellationToken) is not { } me) return ChangeRequestErrors.NoLinkedEmployee;
        var items = await db.EmployeeBankAccounts.AsNoTracking().Where(a => a.EmployeeId == me).OrderByDescending(a => a.CreatedAt).ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<EmployeeBankAccountViewDto>>(items.Select(a => View(a, masked: false)).ToList());
    }

    public async Task<Result<IReadOnlyList<EmployeeBankAccountViewDto>>> Handle(ListEmployeeBankAccountsQuery query, CancellationToken cancellationToken)
    {
        if (!await access.CanSeeEmployeeAsync(HumanResourcePermissions.Employee.Read, query.EmployeeId, cancellationToken))
            return CommonErrors.NotFound(nameof(Employee));
        var full = await access.HasAsync(HumanResourcePermissions.Employee.BankAccount, cancellationToken); // B8
        var items = await db.EmployeeBankAccounts.AsNoTracking().Where(a => a.EmployeeId == query.EmployeeId).OrderByDescending(a => a.CreatedAt)
            .ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<EmployeeBankAccountViewDto>>(items.Select(a => View(a, masked: !full)).ToList());
    }

    public async Task<Result<EmployeeBankAccountViewDto>> Handle(GetChangeRequestBankAccountQuery query, CancellationToken cancellationToken)
    {
        var account = await db.EmployeeBankAccounts.AsNoTracking().FirstOrDefaultAsync(a => a.EmployeeChangeRequestId == query.ChangeRequestId, cancellationToken);
        if (account is null) return BankAccountErrors.NotFound;
        if (await access.MyEmployeeAsync(cancellationToken) == account.EmployeeId) return View(account, masked: false);
        if (!await access.CanSeeEmployeeAsync(HumanResourcePermissions.Employee.Read, account.EmployeeId, cancellationToken))
        {
            denials.OutOfScope("Employee_Change_Request", query.ChangeRequestId); // LN-C17: có thật nhưng ngoài phạm vi → ghi Access_Denied
            return BankAccountErrors.NotFound;
        }
        return View(account, masked: !await access.HasAsync(HumanResourcePermissions.Employee.BankAccount, cancellationToken));
    }

    /// <summary>Đổi kết quả tra tên: tìm thấy + có tên → so tên bỏ dấu; chưa cấu hình/không trả tên → chưa tra; lỗi kết nối → không tra được.</summary>
    internal static BankNameCheck FromInquiry(BankNameInquiry inquiry, string holderName) => inquiry.Outcome switch
    {
        BankInquiryOutcome.Found when !string.IsNullOrWhiteSpace(inquiry.HolderName) => new BankNameCheck(
            BankText.Normalize(inquiry.HolderName) == BankText.Normalize(holderName) ? EmployeeBankAccountNameCheck.Matched : EmployeeBankAccountNameCheck.Mismatch,
            BankText.Normalize(inquiry.HolderName)),
        BankInquiryOutcome.NotFound => new BankNameCheck(EmployeeBankAccountNameCheck.Not_Found, null),
        BankInquiryOutcome.Unavailable => new BankNameCheck(EmployeeBankAccountNameCheck.Unavailable, null),
        _ => new BankNameCheck(EmployeeBankAccountNameCheck.Not_Checked, null),
    };

    internal static EmployeeBankAccountViewDto View(EmployeeBankAccount a, bool masked) => new(a.Id, a.EmployeeChangeRequestId, a.EmployeeId, a.BankCode,
        BankCatalog.Find(a.BankCode)?.ShortName ?? a.BankCode, masked ? BankText.Mask(a.Number) : a.Number, masked, a.HolderName, a.NameMatches,
        a.NameCheck.ToString(), a.BankHolderName, a.Status.ToString(), a.CreatedAt, a.ActivatedAt, a.DeactivatedAt);
}
