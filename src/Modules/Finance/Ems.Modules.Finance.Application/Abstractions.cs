using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Finance.Contracts;
using Ems.Modules.Finance.Domain;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Security.Contracts;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Finance.Application;

public interface IFinanceDbContext : IUnitOfWork
{
    DbSet<Budget> Budgets { get; }
    DbSet<BudgetLine> BudgetLines { get; }
    DbSet<BudgetReservation> BudgetReservations { get; }
    DbSet<FinanceRequest> FinanceRequests { get; }
    DbSet<Payment> Payments { get; }
    DbSet<Debt> Debts { get; }
    DbSet<DebtSettlement> DebtSettlements { get; }
}

/// <summary>Mã quyền FIN (vai trò FIN trong ma trận sổ 06; ADMIN không mặc nhiên có – BR-IAM-02).</summary>
public static class FinancePermissions
{
    [PermissionInfo("Xem ngân sách", "Xem ngân sách trong phạm vi đơn vị.")]
    public const string BudgetRead = "FIN.Budget.Read";
    [PermissionInfo("Quản lý ngân sách", "Tạo, sửa, điều chỉnh (phiên bản mới), đóng ngân sách.")]
    public const string BudgetManage = "FIN.Budget.Manage";
    [PermissionInfo("Trình duyệt ngân sách", "Trình ngân sách vào quy trình duyệt.")]
    public const string BudgetSubmit = "FIN.Budget.Submit";
    [PermissionInfo("Xem báo cáo ngân sách", "Báo cáo ngân sách: đã cam kết, đã chi, còn khả dụng.")]
    public const string BudgetReport = "FIN.Budget.Report";

    [PermissionInfo("Xem đề nghị thu chi", "Xem đề nghị thanh toán, thu, tạm ứng, quyết toán tạm ứng trong phạm vi.")]
    public const string RequestRead = "FIN.FinanceRequest.Read";
    [PermissionInfo("Lập đề nghị thu chi", "Tạo, sửa, hủy đề nghị thanh toán/thu/tạm ứng.")]
    public const string RequestCreate = "FIN.FinanceRequest.Create";
    [PermissionInfo("Trình duyệt đề nghị thu chi", "Trình đề nghị thu chi vào quy trình duyệt.")]
    public const string RequestSubmit = "FIN.FinanceRequest.Submit";

    [PermissionInfo("Xem chứng từ thu chi", "Xem các khoản đã thu, đã chi.")]
    public const string PaymentRead = "FIN.Payment.Read";

    /// <summary>Ghi thanh toán thực tế, đối soát, hủy thanh toán chưa đối soát (API-FIN-08).</summary>
    [PermissionInfo("Ghi nhận thu chi", "Ghi nhận, đối soát, hủy khoản thu/chi.")]
    public const string PaymentManage = "FIN.Payment.Manage";

    /// <summary>FR-FIN-007 xuất chứng từ cho phần mềm kế toán.</summary>
    [PermissionInfo("Xuất dữ liệu kế toán", "Xuất tệp chứng từ cho phần mềm kế toán.", CompanyWideOnly = true)]
    public const string AccountingExport = "FIN.Payment.Export";

    [PermissionInfo("Xem công nợ", "Xem công nợ phải thu, phải trả và các lần thanh toán công nợ.", CompanyWideOnly = true)]
    public const string DebtRead = "FIN.Debt.Read";

    /// <summary>FR-FIN-006: bỏ qua cảnh báo trùng kèm lý do.</summary>
    [PermissionInfo("Vượt cảnh báo trùng chứng từ", "Cho phép vẫn ghi khi hệ thống cảnh báo chứng từ có thể trùng.", Sensitive = true)]
    public const string DuplicateOverride = "FIN.Duplicate.Override";

    /// <summary>FR-FIN-008 dòng tiền, tuổi nợ, số dư tạm ứng.</summary>
    [PermissionInfo("Xem báo cáo tài chính", "Báo cáo dòng tiền và tuổi nợ.", CompanyWideOnly = true)]
    public const string ReportRead = "FIN.Report.Read";
}

internal sealed class FinancePermissionProvider : IPermissionDefinitionProvider
{
    public IEnumerable<PermissionDefinition> GetDefinitions() =>
        typeof(FinancePermissions).GetFields().Select(f => PermissionDefinition.FromCode((string)f.GetValue(null)!));
}

/// <summary>Phạm vi đề nghị: người lập là mình hoặc nhân viên nhận thuộc phạm vi (Self/Department/Assigned_Record).</summary>
internal sealed record RequestScope(IReadOnlyCollection<Guid> EmployeeIds, Guid UserId)
{
    public bool Allows(FinanceRequest request) =>
        request.CreatedByUserId == UserId || (request.EmployeeId is { } e && EmployeeIds.Contains(e));
}

/// <summary>
/// Phạm vi dữ liệu FIN. Ngân sách theo đơn vị (Department) – ngân sách cấp công ty chỉ thấy với phạm vi Company.
/// Đề nghị: Company – mọi đề nghị; còn lại theo <see cref="RequestScope"/>. Thanh toán, công nợ, dòng tiền: phạm vi Company.
/// </summary>
internal sealed class FinAccess(IPermissionService permissions, ICurrentUser currentUser, ISecurityModuleApi security,
    IHumanResourceModuleApi humanResource, TimeProvider clock)
{
    public static readonly Error CompanyScopeRequired = Error.Forbidden("FIN_COMPANY_SCOPE_REQUIRED",
        "Số liệu thanh toán, công nợ, dòng tiền cần quyền phạm vi toàn công ty.");

    public async Task<bool> IsCompanyWideAsync(string permissionCode, CancellationToken cancellationToken) =>
        (await permissions.GetScopesAsync(permissionCode, cancellationToken)).Any(s => s.ScopeType == ScopeTypes.Company);

    /// <summary>Null = mọi ngân sách; ngược lại các đơn vị được xem.</summary>
    public async Task<IReadOnlyCollection<Guid>?> DepartmentsAsync(string permissionCode, CancellationToken cancellationToken)
    {
        var scopes = await permissions.GetScopesAsync(permissionCode, cancellationToken);
        if (scopes.Any(s => s.ScopeType == ScopeTypes.Company)) return null;
        return scopes.Where(s => s.ScopeType == ScopeTypes.Department && s.ScopeId is not null).Select(s => s.ScopeId!.Value).ToHashSet();
    }

    public async Task<bool> CanAccessBudgetAsync(string permissionCode, Budget budget, CancellationToken cancellationToken) =>
        await DepartmentsAsync(permissionCode, cancellationToken) is not { } ids || (budget.DepartmentId is { } d && ids.Contains(d));

    /// <summary>Null = mọi đề nghị.</summary>
    public async Task<RequestScope?> RequestsAsync(string permissionCode, CancellationToken cancellationToken)
    {
        var scopes = await permissions.GetScopesAsync(permissionCode, cancellationToken);
        if (scopes.Any(s => s.ScopeType == ScopeTypes.Company)) return null;
        var ids = scopes.Where(s => s.ScopeType == ScopeTypes.AssignedRecord && s.ScopeId is not null).Select(s => s.ScopeId!.Value).ToHashSet();
        if (scopes.Any(s => s.ScopeType == ScopeTypes.Self) && await security.GetLinkedEmployeeIdAsync(currentUser.UserId, cancellationToken) is { } self)
            ids.Add(self);
        foreach (var department in scopes.Where(s => s.ScopeType == ScopeTypes.Department && s.ScopeId is not null).Select(s => s.ScopeId!.Value).Distinct())
            ids.UnionWith(await humanResource.GetPrimaryEmployeeIdsAsync(department, clock.GetLocalToday(), cancellationToken));
        return new RequestScope(ids, currentUser.UserId);
    }

    public async Task<bool> CanAccessRequestAsync(string permissionCode, FinanceRequest request, CancellationToken cancellationToken) =>
        await RequestsAsync(permissionCode, cancellationToken) is not { } scope || scope.Allows(request);

    /// <summary>Nhân viên nhận đề nghị phải thuộc phạm vi người lập (trừ khi phạm vi Company).</summary>
    public async Task<bool> CanActForEmployeeAsync(string permissionCode, Guid employeeId, CancellationToken cancellationToken) =>
        await RequestsAsync(permissionCode, cancellationToken) is not { } scope || scope.EmployeeIds.Contains(employeeId);
}

/// <summary>Số liệu khoản mục ngân sách.</summary>
internal sealed record LineFigures(decimal Committed, decimal Actual);

/// <summary>
/// Sổ ngân sách (CL04 <c>Finance_Check_Budget()</c>). Khả dụng = duyệt + điều chỉnh − cam kết còn mở − chi thực tế (chi thực tế qua cam kết đã giải phóng
/// phần tương ứng nên không tính trùng – BR-FIN-01). Giữ ngân sách khóa dòng khoản mục (Row_Version) để hai lệnh đồng thời không cùng tiêu phần
/// còn lại: lệnh sau nhận 409 (FR-FIN-002, UAT-X-017).
/// </summary>
internal sealed class BudgetLedger(IFinanceDbContext db, TimeProvider clock)
{
    public async Task<IReadOnlyDictionary<Guid, LineFigures>> FiguresAsync(IReadOnlyCollection<Guid> lineIds, CancellationToken cancellationToken)
    {
        var committed = await db.BudgetReservations.AsNoTracking()
            .Where(r => lineIds.Contains(r.BudgetLineId) && r.Status == BudgetReservationStatus.Open)
            .GroupBy(r => r.BudgetLineId).Select(g => new { g.Key, Sum = g.Sum(r => r.Amount - r.ReleasedAmount) })
            .ToDictionaryAsync(x => x.Key, x => x.Sum, cancellationToken);
        var actual = await (from r in db.BudgetReservations.AsNoTracking()
                            join p in db.Payments.AsNoTracking() on (Guid?)r.SourceId equals p.FinanceRequestId
                            where lineIds.Contains(r.BudgetLineId) && r.SourceType == BudgetReservation.FinanceRequestSource
                                && p.Status != PaymentStatus.Cancelled
                            group p.Amount by r.BudgetLineId into g
                            select new { g.Key, Sum = g.Sum() }).ToDictionaryAsync(x => x.Key, x => x.Sum, cancellationToken);
        return lineIds.Distinct().ToDictionary(id => id, id => new LineFigures(committed.GetValueOrDefault(id), actual.GetValueOrDefault(id)));
    }

    public async Task<decimal> AvailableAsync(BudgetLine line, CancellationToken cancellationToken)
    {
        var figures = (await FiguresAsync([line.Id], cancellationToken))[line.Id];
        return line.TotalAmount - figures.Committed - figures.Actual;
    }

    /// <summary>Giữ ngân sách cho chứng từ nguồn: khoản mục thuộc ngân sách Active, hôm nay trong kỳ, cùng tiền tệ, còn đủ khả dụng.</summary>
    public async Task<Result<BudgetReservation>> ReserveAsync(Guid companyId, Guid budgetLineId, string sourceType, Guid sourceId, decimal amount,
        string currencyCode, CancellationToken cancellationToken)
    {
        var line = await db.BudgetLines.FirstOrDefaultAsync(l => l.Id == budgetLineId, cancellationToken);
        if (line is null) return CommonErrors.NotFound(nameof(BudgetLine));
        var check = await CheckUsableAsync(line, currencyCode, cancellationToken);
        if (check.IsFailure) return check.Error;
        if (amount > await AvailableAsync(line, cancellationToken)) return FinanceErrors.BudgetInsufficient;

        var reservation = BudgetReservation.Create(companyId, line.Id, sourceType, sourceId, amount);
        db.BudgetReservations.Add(reservation);
        db.LockForUpdate(line);
        return reservation;
    }

    /// <summary>Chứng từ nháp đổi số tiền/tiền tệ: kiểm tra lại khả dụng (trừ phần của chính nó).</summary>
    public async Task<Result> ChangeAsync(BudgetReservation reservation, decimal amount, string currencyCode, CancellationToken cancellationToken)
    {
        var line = await db.BudgetLines.FirstAsync(l => l.Id == reservation.BudgetLineId, cancellationToken);
        var check = await CheckUsableAsync(line, currencyCode, cancellationToken);
        if (check.IsFailure) return check;
        if (amount > await AvailableAsync(line, cancellationToken) + reservation.OpenAmount) return FinanceErrors.BudgetInsufficient;
        reservation.ChangeAmount(amount);
        db.LockForUpdate(line);
        return Result.Success();
    }

    /// <summary>
    /// Ghi giao dịch có giữ ngân sách: lệnh song song đã đổi cùng dòng khoản mục → 409 nghiệp vụ (không phải 412 If-Match vì người gọi không gửi phiên bản).
    /// </summary>
    public async Task<Result> SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException ex) when (ex.Entries.Any(e => e.Entity is BudgetLine))
        {
            return FinanceErrors.BudgetChangedConcurrently; // xung đột phiên bản của chính hồ sơ (If-Match) vẫn là 412 như mọi API
        }
    }

    /// <summary>
    /// Khoản mục tương ứng ở phiên bản ngân sách đang hiệu lực cùng mã (cùng Category_Code). Duyệt điều chỉnh ngân sách chuyển cam kết sang dòng của
    /// phiên bản mới, còn phân hệ gọi (PUR) vẫn giữ id dòng đã chọn lúc lập chứng từ → quy đổi tại FIN trước mọi thao tác giữ/kiểm tra/chuyển cam kết.
    /// </summary>
    public async Task<Guid> CurrentLineIdAsync(Guid budgetLineId, CancellationToken cancellationToken)
    {
        var line = await db.BudgetLines.AsNoTracking().FirstOrDefaultAsync(l => l.Id == budgetLineId, cancellationToken);
        if (line is null) return budgetLineId;
        var budget = await db.Budgets.AsNoTracking().FirstAsync(b => b.Id == line.BudgetId, cancellationToken);
        if (budget.Status != BudgetStatus.Superseded) return budgetLineId;
        var current = await (from b in db.Budgets.AsNoTracking()
                             join l in db.BudgetLines.AsNoTracking() on b.Id equals l.BudgetId
                             where b.Code == budget.Code && b.Status == BudgetStatus.Active && l.CategoryCode == line.CategoryCode
                             select (Guid?)l.Id).FirstOrDefaultAsync(cancellationToken);
        return current ?? budgetLineId;
    }

    public async Task<IReadOnlyList<BudgetAmount>> CurrentAsync(IReadOnlyList<BudgetAmount> amounts, CancellationToken cancellationToken)
    {
        var result = new List<BudgetAmount>();
        foreach (var amount in amounts) result.Add(amount with { BudgetLineId = await CurrentLineIdAsync(amount.BudgetLineId, cancellationToken) });
        return result;
    }

    /// <summary>Đổi trạng thái cam kết cũng khóa dòng (đối chiếu đồng thời với lệnh giữ).</summary>
    public async Task LockLineAsync(Guid budgetLineId, CancellationToken cancellationToken) =>
        db.LockForUpdate(await db.BudgetLines.FirstAsync(l => l.Id == budgetLineId, cancellationToken));

    /// <summary>Khoản mục thuộc ngân sách Active, hôm nay trong kỳ, cùng tiền tệ (<paramref name="currencyCode"/> null = không so).</summary>
    public async Task<Result> CheckUsableAsync(BudgetLine line, string? currencyCode, CancellationToken cancellationToken)
    {
        var budget = await db.Budgets.AsNoTracking().FirstAsync(b => b.Id == line.BudgetId, cancellationToken);
        if (budget.Status != BudgetStatus.Active || !budget.Covers(clock.GetLocalToday())) return FinanceErrors.BudgetNotUsable;
        if (currencyCode is not null && !string.Equals(budget.CurrencyCode, Money.Currency(currencyCode), StringComparison.Ordinal))
            return FinanceErrors.CurrencyMismatch;
        return Result.Success();
    }
}
