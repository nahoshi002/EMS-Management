using System.Globalization;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Imports;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Finance.Contracts;
using Ems.Modules.Finance.Domain;
using Ems.Modules.Organization.Contracts;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.Projects.Contracts;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ems.Modules.Finance.Application.Budgets;

// FR-FIN-001 (ngân sách theo công ty, đơn vị, dự án, khoản mục, kỳ; điều chỉnh có phê duyệt), FR-FIN-008 (ngân sách so với thực hiện),
// API-FIN-01..06, BR-FIN-01.

[RequirePermission(FinancePermissions.BudgetRead)]
/// <summary>Code: đúng mã; Search: mã chứa từ khóa (ô tìm kiếm danh sách và ô chọn hồ sơ).</summary>
public sealed record ListBudgetsQuery(PageRequest Page, string? Code, BudgetStatus? Status, string? Search = null) : IQuery<PagedResult<BudgetDto>>;

[RequirePermission(FinancePermissions.BudgetRead)]
public sealed record GetBudgetQuery(Guid Id) : IQuery<BudgetDetailDto>;

[RequirePermission(FinancePermissions.BudgetManage)]
public sealed record CreateBudgetCommand(string Code, Guid? DepartmentId, Guid? ProjectId, DateOnly StartDate, DateOnly EndDate, string CurrencyCode,
    IReadOnlyList<BudgetLineInput> Lines) : ICommand<BudgetDetailDto>;

[RequirePermission(FinancePermissions.BudgetManage)]
public sealed record UpdateBudgetCommand(Guid Id, byte[] RowVersion, Guid? DepartmentId, DateOnly StartDate, DateOnly EndDate, string CurrencyCode,
    IReadOnlyList<BudgetLineInput> Lines) : ICommand<BudgetDetailDto>;

/// <summary>Lập phiên bản điều chỉnh (nháp) từ ngân sách đang dùng.</summary>
[RequirePermission(FinancePermissions.BudgetManage)]
public sealed record ReviseBudgetCommand(Guid Id) : ICommand<BudgetDetailDto>;

[RequirePermission(FinancePermissions.BudgetSubmit)]
public sealed record SubmitBudgetCommand(Guid Id) : ICommand<WorkflowInstanceDto>;

/// <summary>Đóng ngân sách hết dùng (không còn cam kết mở).</summary>
[RequirePermission(FinancePermissions.BudgetManage)]
public sealed record CloseBudgetCommand(Guid Id, byte[] RowVersion) : ICommand<BudgetDetailDto>;

/// <summary>API-FIN-06: <paramref name="BudgetId"/> null = mọi ngân sách đang dùng trong phạm vi.</summary>
[RequirePermission(FinancePermissions.BudgetReport)]
public sealed record GetBudgetReportQuery(Guid? BudgetId) : IQuery<BudgetReportDto>;

internal sealed class BudgetLinesValidator : AbstractValidator<IReadOnlyList<BudgetLineInput>>
{
    public BudgetLinesValidator()
    {
        RuleFor(x => x).NotEmpty().WithMessage("Ngân sách cần ít nhất một khoản mục.");
        RuleForEach(x => x).ChildRules(l => l.RuleFor(x => x.CategoryCode).RequiredText(50));
        RuleFor(x => x).Must(l => l.Select(x => x.CategoryCode?.Trim().ToUpperInvariant()).Distinct().Count() == l.Count)
            .WithMessage("Khoản mục trùng mã.");
    }
}

internal sealed class CreateBudgetValidator : AbstractValidator<CreateBudgetCommand>
{
    public CreateBudgetValidator()
    {
        RuleFor(x => x.Code).RequiredText(30);
        RuleFor(x => x.Lines).SetValidator(new BudgetLinesValidator());
    }
}

internal sealed class UpdateBudgetValidator : AbstractValidator<UpdateBudgetCommand>
{
    public UpdateBudgetValidator() => RuleFor(x => x.Lines).SetValidator(new BudgetLinesValidator());
}

internal sealed class BudgetHandlers(
    IFinanceDbContext db,
    ICurrentUser currentUser,
    FinAccess access,
    BudgetLedger ledger,
    IOrganizationModuleApi organization,
    IWorkflowModuleApi workflow,
    IProjectModuleApi projects,
    TimeProvider clock) :
    IQueryHandler<ListBudgetsQuery, PagedResult<BudgetDto>>,
    IQueryHandler<GetBudgetQuery, BudgetDetailDto>,
    ICommandHandler<CreateBudgetCommand, BudgetDetailDto>,
    ICommandHandler<UpdateBudgetCommand, BudgetDetailDto>,
    ICommandHandler<ReviseBudgetCommand, BudgetDetailDto>,
    ICommandHandler<SubmitBudgetCommand, WorkflowInstanceDto>,
    ICommandHandler<CloseBudgetCommand, BudgetDetailDto>,
    IQueryHandler<GetBudgetReportQuery, BudgetReportDto>
{
    private static readonly SortMap<Budget> Sort = new SortMap<Budget>().Add("code", b => b.Code).Add("startDate", b => b.StartDate)
        .Add("version", b => b.VersionNumber).Default("code");

    public async Task<Result<PagedResult<BudgetDto>>> Handle(ListBudgetsQuery query, CancellationToken cancellationToken)
    {
        var departments = await access.DepartmentsAsync(FinancePermissions.BudgetRead, cancellationToken);
        var code = query.Code?.Trim();
        return await db.Budgets.AsNoTracking()
            .WhereIf(!string.IsNullOrWhiteSpace(query.Search), b => b.Code.Contains(query.Search!.Trim()))
            .WhereIf(departments is not null, b => b.DepartmentId != null && departments!.Contains(b.DepartmentId.Value))
            .WhereIf(!string.IsNullOrEmpty(code), b => b.Code == code)
            .WhereIf(query.Status is not null, b => b.Status == query.Status)
            .ToPageAsync(query.Page, Sort, BudgetMappings.Projection, cancellationToken);
    }

    public async Task<Result<BudgetDetailDto>> Handle(GetBudgetQuery query, CancellationToken cancellationToken)
    {
        var budget = await db.Budgets.AsNoTracking().FirstOrDefaultAsync(b => b.Id == query.Id, cancellationToken);
        if (budget is null || !await access.CanAccessBudgetAsync(FinancePermissions.BudgetRead, budget, cancellationToken))
            return CommonErrors.NotFound(nameof(Budget));
        return await DetailAsync(budget, cancellationToken);
    }

    public async Task<Result<BudgetDetailDto>> Handle(CreateBudgetCommand command, CancellationToken cancellationToken)
    {
        if (command.ProjectId is { } projectId)
        {
            var project = await projects.GetProjectAsync(projectId, cancellationToken);
            if (project is null) return CommonErrors.ReferenceNotFound("Project", "projectId");
            if (!project.IsActive) return FinanceErrors.ProjectNotActive;
        }
        var scope = await CheckDepartmentAsync(command.DepartmentId, cancellationToken);
        if (scope.IsFailure) return scope.Error;
        var code = command.Code.Trim();
        // Mã đã có: điều chỉnh bằng phiên bản mới (Revise), không tạo ngân sách thứ hai cùng mã.
        if (await db.Budgets.AnyAsync(b => b.Code == code, cancellationToken)) return CommonErrors.DuplicateCode(nameof(Budget), code);

        var budget = Budget.Create(currentUser.CompanyId, code, 1, command.DepartmentId, command.StartDate, command.EndDate, command.CurrencyCode,
            command.ProjectId);
        db.Budgets.Add(budget);
        foreach (var input in command.Lines)
            db.BudgetLines.Add(BudgetLine.Create(currentUser.CompanyId, budget.Id, input.CategoryCode.Trim(), input.ApprovedAmount, input.AdjustmentAmount));
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(budget, cancellationToken);
    }

    public async Task<Result<BudgetDetailDto>> Handle(UpdateBudgetCommand command, CancellationToken cancellationToken)
    {
        var budget = await db.Budgets.FirstOrDefaultAsync(b => b.Id == command.Id, cancellationToken);
        if (budget is null || !await access.CanAccessBudgetAsync(FinancePermissions.BudgetManage, budget, cancellationToken))
            return CommonErrors.NotFound(nameof(Budget));
        var version = db.CheckAndTrackVersion(budget, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (!budget.IsDraft) return FinanceErrors.BudgetNotDraft;

        var lines = await db.BudgetLines.Where(l => l.BudgetId == budget.Id).ToListAsync(cancellationToken);
        var inputs = command.Lines.ToDictionary(l => l.CategoryCode.Trim().ToUpperInvariant());
        if (budget.IsRevision)
        {
            // Bản điều chỉnh: giữ số duyệt gốc của khoản mục cũ; khoản mục mới có số duyệt gốc = 0.
            foreach (var line in lines)
            {
                if (!inputs.TryGetValue(line.CategoryCode, out var input)) continue;
                if (input.ApprovedAmount != line.ApprovedAmount) return FinanceErrors.RevisionHeaderFixed;
                line.SetAmounts(line.ApprovedAmount, input.AdjustmentAmount);
            }
            if (inputs.Values.Any(i => lines.All(l => l.CategoryCode != i.CategoryCode.Trim().ToUpperInvariant()) && i.ApprovedAmount != 0))
                return FinanceErrors.RevisionHeaderFixed;
        }
        else
        {
            if (command.DepartmentId != budget.DepartmentId)
            {
                var scope = await CheckDepartmentAsync(command.DepartmentId, cancellationToken);
                if (scope.IsFailure) return scope.Error;
            }
            budget.Update(command.DepartmentId, command.StartDate, command.EndDate, command.CurrencyCode);
            // Không xóa cứng dòng: khoản mục bỏ khỏi danh sách đưa về 0.
            foreach (var line in lines)
                if (inputs.TryGetValue(line.CategoryCode, out var input)) line.SetAmounts(input.ApprovedAmount, input.AdjustmentAmount);
                else line.SetAmounts(0, 0);
        }
        foreach (var (category, input) in inputs.Where(i => lines.All(l => l.CategoryCode != i.Key)))
            db.BudgetLines.Add(BudgetLine.Create(currentUser.CompanyId, budget.Id, category, input.ApprovedAmount, input.AdjustmentAmount));
        db.LockForUpdate(budget); // đổi dòng cũng đổi phiên bản hồ sơ (bản trình duyệt khớp nội dung)
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(budget, cancellationToken);
    }

    public async Task<Result<BudgetDetailDto>> Handle(ReviseBudgetCommand command, CancellationToken cancellationToken)
    {
        var current = await db.Budgets.AsNoTracking().FirstOrDefaultAsync(b => b.Id == command.Id, cancellationToken);
        if (current is null || !await access.CanAccessBudgetAsync(FinancePermissions.BudgetManage, current, cancellationToken))
            return CommonErrors.NotFound(nameof(Budget));
        if (current.Status != BudgetStatus.Active) return FinanceErrors.BudgetNotActive;
        if (await db.Budgets.AnyAsync(b => b.Code == current.Code && b.Status == BudgetStatus.Draft, cancellationToken)) return FinanceErrors.RevisionOpen;

        var next = await db.Budgets.Where(b => b.Code == current.Code).MaxAsync(b => b.VersionNumber, cancellationToken) + 1;
        var revision = Budget.Create(currentUser.CompanyId, current.Code, next, current.DepartmentId, current.StartDate, current.EndDate, current.CurrencyCode,
            current.ProjectId);
        db.Budgets.Add(revision);
        foreach (var line in await db.BudgetLines.AsNoTracking().Where(l => l.BudgetId == current.Id).ToListAsync(cancellationToken))
            db.BudgetLines.Add(BudgetLine.Create(currentUser.CompanyId, revision.Id, line.CategoryCode, line.ApprovedAmount, line.AdjustmentAmount));
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(revision, cancellationToken);
    }

    public async Task<Result<WorkflowInstanceDto>> Handle(SubmitBudgetCommand command, CancellationToken cancellationToken)
    {
        var budget = await db.Budgets.AsNoTracking().FirstOrDefaultAsync(b => b.Id == command.Id, cancellationToken);
        if (budget is null || !await access.CanAccessBudgetAsync(FinancePermissions.BudgetSubmit, budget, cancellationToken))
            return CommonErrors.NotFound(nameof(Budget));
        return await workflow.SubmitAsync(BudgetWorkflow.Type, budget.Id, cancellationToken);
    }

    public async Task<Result<BudgetDetailDto>> Handle(CloseBudgetCommand command, CancellationToken cancellationToken)
    {
        var budget = await db.Budgets.FirstOrDefaultAsync(b => b.Id == command.Id, cancellationToken);
        if (budget is null || !await access.CanAccessBudgetAsync(FinancePermissions.BudgetManage, budget, cancellationToken))
            return CommonErrors.NotFound(nameof(Budget));
        var version = db.CheckAndTrackVersion(budget, command.RowVersion);
        if (version.IsFailure) return version.Error;
        var lineIds = db.BudgetLines.Where(l => l.BudgetId == budget.Id).Select(l => l.Id);
        if (await db.BudgetReservations.AnyAsync(r => lineIds.Contains(r.BudgetLineId) && r.Status == BudgetReservationStatus.Open, cancellationToken))
            return FinanceErrors.BudgetHasOpenReservations;
        budget.Close();
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(budget, cancellationToken);
    }

    public async Task<Result<BudgetReportDto>> Handle(GetBudgetReportQuery query, CancellationToken cancellationToken)
    {
        var departments = await access.DepartmentsAsync(FinancePermissions.BudgetReport, cancellationToken);
        var budgets = await db.Budgets.AsNoTracking()
            .WhereIf(query.BudgetId is not null, b => b.Id == query.BudgetId)
            .WhereIf(query.BudgetId is null, b => b.Status == BudgetStatus.Active)
            .WhereIf(departments is not null, b => b.DepartmentId != null && departments!.Contains(b.DepartmentId.Value))
            .OrderBy(b => b.Code).ToListAsync(cancellationToken);
        if (query.BudgetId is not null && budgets.Count == 0) return CommonErrors.NotFound(nameof(Budget));

        var budgetIds = budgets.Select(b => b.Id).ToList();
        var lines = await db.BudgetLines.AsNoTracking().Where(l => budgetIds.Contains(l.BudgetId)).OrderBy(l => l.CategoryCode).ToListAsync(cancellationToken);
        var lineIds = lines.Select(l => l.Id).ToList();
        var figures = await ledger.FiguresAsync(lineIds, cancellationToken);
        var reservations = await db.BudgetReservations.AsNoTracking().Where(r => lineIds.Contains(r.BudgetLineId)).ToListAsync(cancellationToken);
        var sourceIds = reservations.Select(r => (Guid?)r.SourceId).ToList();
        var paid = await db.Payments.AsNoTracking().Where(p => sourceIds.Contains(p.FinanceRequestId) && p.Status != PaymentStatus.Cancelled)
            .GroupBy(p => p.FinanceRequestId!.Value).Select(g => new { g.Key, Sum = g.Sum(p => p.Amount) })
            .ToDictionaryAsync(x => x.Key, x => x.Sum, cancellationToken);
        var names = await organization.GetDepartmentsAsync(budgets.Where(b => b.DepartmentId is not null).Select(b => b.DepartmentId!.Value).Distinct().ToList(),
            cancellationToken);

        var rows = (from b in budgets
                    join l in lines on b.Id equals l.BudgetId
                    let f = figures[l.Id]
                    select new BudgetReportRowDto(b.Id, b.Code, b.VersionNumber, b.DepartmentId,
                        b.DepartmentId is { } d ? names.GetValueOrDefault(d)?.Name : null, b.StartDate, b.EndDate, b.CurrencyCode, l.CategoryCode,
                        l.ApprovedAmount, l.AdjustmentAmount, l.TotalAmount, f.Committed, f.Actual, l.TotalAmount - f.Committed - f.Actual,
                        reservations.Where(r => r.BudgetLineId == l.Id).OrderBy(r => r.CreatedAt)
                            .Select(r => new ReservationSourceDto(r.Id, r.SourceType, r.SourceId, r.Amount, r.ReleasedAmount, r.Status.ToString(),
                                paid.GetValueOrDefault(r.SourceId))).ToList())).ToList();
        return new BudgetReportDto(clock.GetUtcNow(), CountedStatuses, rows);
    }

    /// <summary>Trạng thái được tính vào số liệu (FR-FIN-008 "ghi rõ trạng thái được tính").</summary>
    internal static readonly IReadOnlyList<string> CountedStatuses =
    [
        "Cam kết: Budget_Reservation_Status = Open (Amount − Released_Amount)",
        "Đã chi: Payment_Status ∈ {Recorded, Reconciled} của chứng từ có cam kết",
        "Danh sách mặc định: Budget_Status = Active",
    ];

    private async Task<Result> CheckDepartmentAsync(Guid? departmentId, CancellationToken cancellationToken)
    {
        var allowed = await access.DepartmentsAsync(FinancePermissions.BudgetManage, cancellationToken);
        if (departmentId is null) return allowed is null ? Result.Success() : CommonErrors.NotFound("Department");
        if (allowed is not null && !allowed.Contains(departmentId.Value)) return CommonErrors.NotFound("Department");
        return await organization.DepartmentExistsAsync(departmentId.Value, cancellationToken) ? Result.Success() : CommonErrors.NotFound("Department");
    }

    private async Task<BudgetDetailDto> DetailAsync(Budget budget, CancellationToken cancellationToken)
    {
        var lines = await db.BudgetLines.AsNoTracking().Where(l => l.BudgetId == budget.Id).OrderBy(l => l.CategoryCode).ToListAsync(cancellationToken);
        var figures = await ledger.FiguresAsync(lines.Select(l => l.Id).ToList(), cancellationToken);
        return new BudgetDetailDto(budget.ToDto(), lines.Select(l =>
        {
            var f = figures[l.Id];
            return new BudgetLineFigureDto(l.Id, l.CategoryCode, l.ApprovedAmount, l.AdjustmentAmount, l.TotalAmount, f.Committed, f.Actual,
                l.TotalAmount - f.Committed - f.Actual);
        }).ToList());
    }
}

/// <summary>CSV báo cáo ngân sách (API-FIN-06 Format=csv).</summary>
public static class BudgetReportCsv
{
    public static byte[] Write(BudgetReportDto report)
    {
        static string N(decimal v) => v.ToString("0.####", CultureInfo.InvariantCulture);
        return Csv.Write(new[]
            {
                new[] { "Budget_Code", "Budget_Version_Number", "Department_Name", "Budget_Start_Date", "Budget_End_Date", "Budget_Currency_Code",
                    "Budget_Line_Category_Code", "Budget_Line_Approved_Amount", "Budget_Line_Adjustment_Amount", "Total", "Committed", "Actual",
                    "Available", "As_Of" },
            }
            .Concat(report.Rows.Select(r => new[]
            {
                r.BudgetCode, r.VersionNumber.ToString(CultureInfo.InvariantCulture), r.DepartmentName, r.StartDate.ToString("yyyy-MM-dd"),
                r.EndDate.ToString("yyyy-MM-dd"), r.CurrencyCode, r.CategoryCode, N(r.ApprovedAmount), N(r.AdjustmentAmount), N(r.TotalAmount),
                N(r.CommittedAmount), N(r.ActualAmount), N(r.AvailableAmount), report.AsOf.ToString("O"),
            })));
    }
}

/// <summary>
/// Ngân sách là hồ sơ nguồn quy trình duyệt (Resource_Type = "Budget"). Duyệt bản gốc → Active; duyệt bản điều chỉnh → bản trước Superseded,
/// cam kết chuyển sang khoản mục cùng mã của bản mới. Khi quyết định: ngân sách sau điều chỉnh không thấp hơn phần đã cam kết + đã chi.
/// </summary>
internal sealed class BudgetWorkflow(IFinanceDbContext db, BudgetLedger ledger, ILogger<BudgetWorkflow> logger)
    : IWorkflowResourceProvider, IWorkflowOutcomeHandler
{
    public const string Type = "Budget";

    public string ResourceType => Type;

    public static string VersionOf(Budget b) => $"{Convert.ToBase64String(b.RowVersion)}|{(b.UpdatedAt ?? b.CreatedAt).UtcTicks}";

    public async Task<Result<WorkflowResourceSnapshot>> GetSnapshotAsync(Guid resourceId, CancellationToken cancellationToken = default)
    {
        var budget = await db.Budgets.AsNoTracking().FirstOrDefaultAsync(b => b.Id == resourceId, cancellationToken);
        if (budget is null) return CommonErrors.NotFound(nameof(Budget));
        if (!budget.IsDraft) return FinanceErrors.BudgetNotDraft;
        var lines = await db.BudgetLines.AsNoTracking().Where(l => l.BudgetId == budget.Id).ToListAsync(cancellationToken);
        if (budget.IsRevision)
        {
            var previous = await PreviousAsync(budget, cancellationToken);
            if (previous is null) return FinanceErrors.BudgetNotActive;
            var oldLines = await db.BudgetLines.AsNoTracking().Where(l => l.BudgetId == previous.Id).ToListAsync(cancellationToken);
            var figures = await ledger.FiguresAsync(oldLines.Select(l => l.Id).ToList(), cancellationToken);
            foreach (var old in oldLines)
            {
                var used = figures[old.Id].Committed + figures[old.Id].Actual;
                if (used > (lines.FirstOrDefault(l => l.CategoryCode == old.CategoryCode)?.TotalAmount ?? 0)) return FinanceErrors.BudgetBelowCommitted;
            }
        }
        // Người lập (không phải người trình) không tự duyệt cuối (BR-WF-01); số tiền = tổng sau điều chỉnh (điều kiện minAmount).
        return new WorkflowResourceSnapshot(VersionOf(budget), budget.CreatedByUserId, lines.Sum(l => l.TotalAmount));
    }

    public async Task ApplyAsync(WorkflowCompletion completion, CancellationToken cancellationToken = default)
    {
        if (completion.Outcome != WorkflowOutcome.Approved) return; // từ chối/trả lại: bản nháp giữ nguyên để sửa và trình lại
        var budget = await db.Budgets.FirstOrDefaultAsync(b => b.Id == completion.ResourceId, cancellationToken);
        if (budget is null || !budget.IsDraft) return;
        if (VersionOf(budget) != completion.ResourceVersion)
        {
            logger.LogWarning("Ngân sách {BudgetId} đã đổi sau khi trình (quy trình {InstanceId}).", budget.Id, completion.InstanceId);
            return;
        }
        if (budget.IsRevision && await PreviousAsync(budget, cancellationToken, tracking: true) is { } previous)
        {
            var newLines = await db.BudgetLines.Where(l => l.BudgetId == budget.Id).ToDictionaryAsync(l => l.CategoryCode, cancellationToken);
            var oldLines = await db.BudgetLines.Where(l => l.BudgetId == previous.Id).ToListAsync(cancellationToken);
            var oldIds = oldLines.Select(l => l.Id).ToList();
            foreach (var reservation in await db.BudgetReservations.Where(r => oldIds.Contains(r.BudgetLineId)).ToListAsync(cancellationToken))
                reservation.MoveTo(newLines[oldLines.First(l => l.Id == reservation.BudgetLineId).CategoryCode].Id);
            foreach (var line in oldLines) db.LockForUpdate(line);
            previous.Supersede();
        }
        budget.Activate();
        await db.SaveChangesAsync(cancellationToken);
    }

    private Task<Budget?> PreviousAsync(Budget revision, CancellationToken cancellationToken, bool tracking = false) =>
        (tracking ? db.Budgets : db.Budgets.AsNoTracking())
            .FirstOrDefaultAsync(b => b.Code == revision.Code && b.Status == BudgetStatus.Active && b.VersionNumber < revision.VersionNumber, cancellationToken);
}
