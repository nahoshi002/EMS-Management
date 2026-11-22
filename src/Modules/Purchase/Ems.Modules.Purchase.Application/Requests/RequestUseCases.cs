using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Documents.Contracts;
using Ems.Modules.Finance.Contracts;
using Ems.Modules.Organization.Contracts;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.Projects.Contracts;
using Ems.Modules.Purchase.Contracts;
using Ems.Modules.Purchase.Domain;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ems.Modules.Purchase.Application.Requests;

// FR-PUR-001 (nhu cầu từ phòng ban với lý do, dự toán, nguồn ngân sách), FR-PUR-002 (duyệt, kiểm tra ngân sách), FR-PUR-003 (báo giá, lựa chọn),
// API-PUR-07, UI-PUR-01, UAT-065..067.

[RequirePermission(PurchasePermissions.RequestRead)]
/// <summary>Search: theo số đề nghị, lý do hoặc mô tả dòng hàng.</summary>
/// <param name="AwaitingOrder">Đã duyệt nhưng chưa có đơn mua còn hiệu lực – thẻ trang chủ PUR.Requests_Awaiting_Order.</param>
public sealed record ListPurchaseRequestsQuery(PageRequest Page, PurchaseRequestStatus? Status, Guid? DepartmentId, string? Search = null, bool AwaitingOrder = false)
    : IQuery<PagedResult<PurchaseRequestDto>>;

[RequirePermission(PurchasePermissions.RequestRead)]
public sealed record GetPurchaseRequestQuery(Guid Id) : IQuery<PurchaseRequestDetailDto>;

[RequirePermission(PurchasePermissions.RequestCreate)]
public sealed record CreatePurchaseRequestCommand(Guid DepartmentId, Guid? ProjectId, string Number, string Reason,
    IReadOnlyList<PurchaseRequestLineInput> Lines) : ICommand<PurchaseRequestDetailDto>;

[RequirePermission(PurchasePermissions.RequestCreate)]
public sealed record UpdatePurchaseRequestCommand(Guid Id, byte[] RowVersion, Guid DepartmentId, string Reason, IReadOnlyList<PurchaseRequestLineInput> Lines)
    : ICommand<PurchaseRequestDetailDto>;

/// <summary>Trình duyệt: kiểm tra khả dụng ngân sách từng khoản mục (không giữ – giữ khi trình đơn mua).</summary>
[RequirePermission(PurchasePermissions.RequestSubmit)]
public sealed record SubmitPurchaseRequestCommand(Guid Id) : ICommand<WorkflowInstanceDto>;

[RequirePermission(PurchasePermissions.RequestCreate)]
public sealed record CancelPurchaseRequestCommand(Guid Id, byte[] RowVersion) : ICommand<PurchaseRequestDetailDto>;

/// <summary>Đóng nhu cầu đã duyệt (đã đặt đủ hoặc không mua tiếp).</summary>
[RequirePermission(PurchasePermissions.RequestCreate)]
public sealed record ClosePurchaseRequestCommand(Guid Id, byte[] RowVersion) : ICommand<PurchaseRequestDetailDto>;

[RequirePermission(PurchasePermissions.QuotationManage)]
public sealed record CreateQuotationCommand(Guid PurchaseRequestId, Guid SupplierId, decimal Amount, string CurrencyCode, DateOnly? ValidTo, Guid? DocumentId)
    : ICommand<SupplierQuotationDto>;

/// <summary>FR-PUR-003: đủ số báo giá còn hiệu lực theo chính sách cấu hình; căn cứ lựa chọn ghi Audit_Log.</summary>
[RequirePermission(PurchasePermissions.QuotationManage)]
public sealed record SelectQuotationCommand(Guid Id, string Reason) : ICommand<SupplierQuotationDto>;

internal sealed class RequestLinesValidator : AbstractValidator<IReadOnlyList<PurchaseRequestLineInput>>
{
    public RequestLinesValidator()
    {
        RuleFor(x => x).NotEmpty().WithMessage("Nhu cầu cần ít nhất một dòng.");
        RuleForEach(x => x).ChildRules(l =>
        {
            l.RuleFor(x => x.Description).RequiredText(500);
            l.RuleFor(x => x.Quantity).GreaterThanOrEqualTo(0);
            l.RuleFor(x => x.EstimatedAmount).GreaterThanOrEqualTo(0);
            l.RuleFor(x => x.BudgetLineId).RequiredId().WithMessage("Mỗi dòng phải có nguồn ngân sách (UAT-065).");
        });
    }
}

internal sealed class CreatePurchaseRequestValidator : AbstractValidator<CreatePurchaseRequestCommand>
{
    public CreatePurchaseRequestValidator()
    {
        RuleFor(x => x.Number).RequiredText(50);
        RuleFor(x => x.Reason).RequiredText(1000);
        RuleFor(x => x.DepartmentId).RequiredId();
        RuleFor(x => x.ProjectId).NotEqual(Guid.Empty);
        RuleFor(x => x.Lines).SetValidator(new RequestLinesValidator());
    }
}

internal sealed class UpdatePurchaseRequestValidator : AbstractValidator<UpdatePurchaseRequestCommand>
{
    public UpdatePurchaseRequestValidator()
    {
        RuleFor(x => x.Reason).RequiredText(1000);
        RuleFor(x => x.Lines).SetValidator(new RequestLinesValidator());
    }
}

internal sealed class SelectQuotationValidator : AbstractValidator<SelectQuotationCommand>
{
    public SelectQuotationValidator() => RuleFor(x => x.Reason).RequiredText(1000);
}

internal sealed class PurchaseRequestHandlers(
    IPurchaseDbContext db,
    ICurrentUser currentUser,
    PurAccess access,
    IOrganizationModuleApi organization,
    IDocumentsModuleApi documents,
    IFinanceModuleApi finance,
    IWorkflowModuleApi workflow,
    IProjectModuleApi projects,
    IOptions<PurchaseOptions> options,
    TimeProvider clock) :
    IQueryHandler<ListPurchaseRequestsQuery, PagedResult<PurchaseRequestDto>>,
    IQueryHandler<GetPurchaseRequestQuery, PurchaseRequestDetailDto>,
    ICommandHandler<CreatePurchaseRequestCommand, PurchaseRequestDetailDto>,
    ICommandHandler<UpdatePurchaseRequestCommand, PurchaseRequestDetailDto>,
    ICommandHandler<SubmitPurchaseRequestCommand, WorkflowInstanceDto>,
    ICommandHandler<CancelPurchaseRequestCommand, PurchaseRequestDetailDto>,
    ICommandHandler<ClosePurchaseRequestCommand, PurchaseRequestDetailDto>,
    ICommandHandler<CreateQuotationCommand, SupplierQuotationDto>,
    ICommandHandler<SelectQuotationCommand, SupplierQuotationDto>
{
    private static readonly SortMap<PurchaseRequest> Sort = new SortMap<PurchaseRequest>().Add("number", r => r.Number)
        .Add("createdAt", r => r.CreatedAt).Default("-createdAt");

    public async Task<Result<PagedResult<PurchaseRequestDto>>> Handle(ListPurchaseRequestsQuery query, CancellationToken cancellationToken)
    {
        var scope = await access.ScopeAsync(PurchasePermissions.RequestRead, cancellationToken);
        var departments = scope?.Departments.ToList();
        var me = currentUser.UserId;
        return await db.PurchaseRequests.AsNoTracking()
            .WhereIf(query.AwaitingOrder, r => r.Status == PurchaseRequestStatus.Approved && !db.PurchaseOrders.Any(o => o.PurchaseRequestId == r.Id
                && o.Status != PurchaseOrderStatus.Cancelled && o.Status != PurchaseOrderStatus.Superseded))
            .WhereIf(!string.IsNullOrWhiteSpace(query.Search), r => r.Number.Contains(query.Search!.Trim()) || r.Reason.Contains(query.Search!.Trim())
                || db.PurchaseRequestLines.Any(l => l.PurchaseRequestId == r.Id && l.Description.Contains(query.Search!.Trim())))
            .WhereIf(scope is not null, r => departments!.Contains(r.DepartmentId) || r.CreatedByUserId == me)
            .WhereIf(query.Status is not null, r => r.Status == query.Status)
            .WhereIf(query.DepartmentId is not null, r => r.DepartmentId == query.DepartmentId)
            .ToPageAsync(query.Page, Sort, PurchaseRequestMappings.Projection, cancellationToken);
    }

    public async Task<Result<PurchaseRequestDetailDto>> Handle(GetPurchaseRequestQuery query, CancellationToken cancellationToken)
    {
        var request = await db.PurchaseRequests.AsNoTracking().FirstOrDefaultAsync(r => r.Id == query.Id, cancellationToken);
        if (request is null || !await access.CanAccessRequestAsync(PurchasePermissions.RequestRead, request, cancellationToken))
            return CommonErrors.NotFound(nameof(PurchaseRequest));
        return await DetailAsync(request, cancellationToken);
    }

    public async Task<Result<PurchaseRequestDetailDto>> Handle(CreatePurchaseRequestCommand command, CancellationToken cancellationToken)
    {
        var department = await CheckDepartmentAsync(command.DepartmentId, cancellationToken);
        if (department.IsFailure) return department.Error;
        var number = command.Number.Trim();
        if (await db.PurchaseRequests.AnyAsync(r => r.Number == number, cancellationToken)) return CommonErrors.DuplicateCode(nameof(PurchaseRequest), number);
        if (command.ProjectId is { } projectId)
        {
            var project = await projects.GetProjectAsync(projectId, cancellationToken);
            if (project is null) return CommonErrors.ReferenceNotFound("Project", "projectId");
            if (!project.IsActive) return PurchaseErrors.ProjectNotActive;
        }

        var request = PurchaseRequest.Create(currentUser.CompanyId, command.DepartmentId, number, command.Reason, command.ProjectId);
        db.PurchaseRequests.Add(request);
        foreach (var line in command.Lines)
            db.PurchaseRequestLines.Add(PurchaseRequestLine.Create(currentUser.CompanyId, request.Id, line.Description, line.Quantity, line.EstimatedAmount,
                line.BudgetLineId));
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(request, cancellationToken);
    }

    public async Task<Result<PurchaseRequestDetailDto>> Handle(UpdatePurchaseRequestCommand command, CancellationToken cancellationToken)
    {
        var request = await db.PurchaseRequests.FirstOrDefaultAsync(r => r.Id == command.Id, cancellationToken);
        if (request is null || !await access.CanAccessRequestAsync(PurchasePermissions.RequestCreate, request, cancellationToken))
            return CommonErrors.NotFound(nameof(PurchaseRequest));
        var version = db.CheckAndTrackVersion(request, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (!request.IsDraft) return PurchaseErrors.RequestNotDraft;
        if (command.DepartmentId != request.DepartmentId)
        {
            var department = await CheckDepartmentAsync(command.DepartmentId, cancellationToken);
            if (department.IsFailure) return department.Error;
        }
        request.Update(command.DepartmentId, command.Reason);
        var lines = await db.PurchaseRequestLines.Where(l => l.PurchaseRequestId == request.Id).ToListAsync(cancellationToken);
        foreach (var input in command.Lines)
        {
            if (input.Id is { } id)
            {
                var line = lines.FirstOrDefault(l => l.Id == id);
                if (line is null) return CommonErrors.NotFound(nameof(PurchaseRequestLine));
                line.Set(input.Description, input.Quantity, input.EstimatedAmount, input.BudgetLineId);
            }
            else
            {
                db.PurchaseRequestLines.Add(PurchaseRequestLine.Create(currentUser.CompanyId, request.Id, input.Description, input.Quantity,
                    input.EstimatedAmount, input.BudgetLineId));
            }
        }
        db.LockForUpdate(request);
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(request, cancellationToken);
    }

    public async Task<Result<WorkflowInstanceDto>> Handle(SubmitPurchaseRequestCommand command, CancellationToken cancellationToken)
    {
        var request = await db.PurchaseRequests.AsNoTracking().FirstOrDefaultAsync(r => r.Id == command.Id, cancellationToken);
        if (request is null || !await access.CanAccessRequestAsync(PurchasePermissions.RequestSubmit, request, cancellationToken))
            return CommonErrors.NotFound(nameof(PurchaseRequest));
        if (!request.IsDraft) return PurchaseErrors.RequestNotDraft;
        var lines = await db.PurchaseRequestLines.AsNoTracking().Where(l => l.PurchaseRequestId == request.Id && l.Quantity > 0).ToListAsync(cancellationToken);
        if (lines.Count == 0) return PurchaseErrors.RequestEmpty;
        // FR-PUR-002: duyệt theo hạn mức và kiểm tra ngân sách (khả dụng tại lúc trình).
        var budget = await finance.CheckBudgetAsync(lines.Select(l => new BudgetAmount(l.BudgetLineId!.Value, l.EstimatedAmount)).ToList(), null,
            cancellationToken);
        if (budget.IsFailure) return budget.Error;
        return await workflow.SubmitAsync(RequestWorkflow.Type, request.Id, cancellationToken);
    }

    public async Task<Result<PurchaseRequestDetailDto>> Handle(CancelPurchaseRequestCommand command, CancellationToken cancellationToken) =>
        await ChangeAsync(command.Id, command.RowVersion, async r =>
        {
            if (await db.PurchaseOrders.AnyAsync(o => o.PurchaseRequestId == r.Id && o.Status != PurchaseOrderStatus.Cancelled, cancellationToken))
                return PurchaseErrors.RequestNotCancellable;
            r.Cancel();
            return Result.Success();
        }, cancellationToken);

    public async Task<Result<PurchaseRequestDetailDto>> Handle(ClosePurchaseRequestCommand command, CancellationToken cancellationToken) =>
        await ChangeAsync(command.Id, command.RowVersion, r =>
        {
            r.Close();
            return Task.FromResult(Result.Success());
        }, cancellationToken);

    public async Task<Result<SupplierQuotationDto>> Handle(CreateQuotationCommand command, CancellationToken cancellationToken)
    {
        var request = await db.PurchaseRequests.AsNoTracking().FirstOrDefaultAsync(r => r.Id == command.PurchaseRequestId, cancellationToken);
        if (request is null || !await access.CanAccessRequestAsync(PurchasePermissions.QuotationManage, request, cancellationToken))
            return CommonErrors.NotFound(nameof(PurchaseRequest));
        if (request.Status != PurchaseRequestStatus.Approved) return PurchaseErrors.RequestNotApproved;
        var supplier = await db.Suppliers.AsNoTracking().FirstOrDefaultAsync(s => s.Id == command.SupplierId, cancellationToken);
        if (supplier is null) return CommonErrors.NotFound(nameof(Supplier));
        if (!supplier.IsActive) return PurchaseErrors.SupplierInactive;
        if (command.DocumentId is { } doc && !await documents.DocumentExistsAsync(doc, cancellationToken)) return CommonErrors.NotFound("Document");

        var quotation = SupplierQuotation.Create(currentUser.CompanyId, supplier.Id, request.Id, command.Amount, command.CurrencyCode, command.ValidTo,
            command.DocumentId);
        db.SupplierQuotations.Add(quotation);
        await db.SaveChangesAsync(cancellationToken);
        return quotation.ToDto();
    }

    public async Task<Result<SupplierQuotationDto>> Handle(SelectQuotationCommand command, CancellationToken cancellationToken)
    {
        var quotation = await db.SupplierQuotations.FirstOrDefaultAsync(q => q.Id == command.Id, cancellationToken);
        if (quotation is null) return CommonErrors.NotFound(nameof(SupplierQuotation));
        var request = await db.PurchaseRequests.AsNoTracking().FirstAsync(r => r.Id == quotation.PurchaseRequestId, cancellationToken);
        if (!await access.CanAccessRequestAsync(PurchasePermissions.QuotationManage, request, cancellationToken))
            return CommonErrors.NotFound(nameof(SupplierQuotation));
        if (request.Status != PurchaseRequestStatus.Approved) return PurchaseErrors.RequestNotApproved;
        if (await db.PurchaseOrders.AnyAsync(o => o.PurchaseRequestId == request.Id && o.Status != PurchaseOrderStatus.Cancelled, cancellationToken))
            return PurchaseErrors.RequestNotCancellable; // đã đặt hàng theo lựa chọn cũ

        var today = clock.GetLocalToday();
        var all = await db.SupplierQuotations.Where(q => q.PurchaseRequestId == request.Id).ToListAsync(cancellationToken);
        var estimated = await db.PurchaseRequestLines.Where(l => l.PurchaseRequestId == request.Id).SumAsync(l => l.EstimatedAmount, cancellationToken);
        var required = options.Value.RequiredQuotations(estimated);
        var valid = all.Count(q => q.IsValidOn(today));
        if (valid < required) return PurchaseErrors.QuotationsRequired(required, valid);

        quotation.Select(today);
        foreach (var other in all.Where(q => q.Id != quotation.Id)) other.Unselect();
        db.RecordAccess("Supplier_Quotation", quotation.Id, "Select",
            new { reason = command.Reason.Trim(), required, valid, compared = all.Select(q => new { q.Id, q.SupplierId, q.Amount, q.CurrencyCode }) });
        await db.SaveChangesAsync(cancellationToken);
        return quotation.ToDto();
    }

    private async Task<Result<PurchaseRequestDetailDto>> ChangeAsync(Guid id, byte[] rowVersion, Func<PurchaseRequest, Task<Result>> change,
        CancellationToken cancellationToken)
    {
        var request = await db.PurchaseRequests.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
        if (request is null || !await access.CanAccessRequestAsync(PurchasePermissions.RequestCreate, request, cancellationToken))
            return CommonErrors.NotFound(nameof(PurchaseRequest));
        var version = db.CheckAndTrackVersion(request, rowVersion);
        if (version.IsFailure) return version.Error;
        var changed = await change(request);
        if (changed.IsFailure) return changed.Error;
        await db.SaveChangesAsync(cancellationToken);
        return await DetailAsync(request, cancellationToken);
    }

    private async Task<Result> CheckDepartmentAsync(Guid departmentId, CancellationToken cancellationToken)
    {
        if (await access.ScopeAsync(PurchasePermissions.RequestCreate, cancellationToken) is { } scope && !scope.Departments.Contains(departmentId))
            return CommonErrors.NotFound("Department");
        return await organization.DepartmentExistsAsync(departmentId, cancellationToken) ? Result.Success() : CommonErrors.NotFound("Department");
    }

    private async Task<PurchaseRequestDetailDto> DetailAsync(PurchaseRequest request, CancellationToken cancellationToken)
    {
        var lines = await db.PurchaseRequestLines.AsNoTracking().Where(l => l.PurchaseRequestId == request.Id).OrderBy(l => l.CreatedAt)
            .Select(PurchaseRequestLineMappings.Projection).ToListAsync(cancellationToken);
        var quotations = await db.SupplierQuotations.AsNoTracking().Where(q => q.PurchaseRequestId == request.Id).OrderBy(q => q.CreatedAt)
            .Select(SupplierQuotationMappings.Projection).ToListAsync(cancellationToken);
        var total = lines.Sum(l => l.EstimatedAmount);
        return new PurchaseRequestDetailDto(request.ToDto(), lines, total, quotations, options.Value.RequiredQuotations(total));
    }
}

/// <summary>
/// Nhu cầu mua là hồ sơ nguồn quy trình duyệt (Resource_Type = "Purchase_Request"): duyệt → Approved; từ chối → Rejected;
/// trả bổ sung → giữ Draft để sửa (FR-PUR-002). Khi quyết định, ngân sách được kiểm tra lại.
/// </summary>
internal sealed class RequestWorkflow(IPurchaseDbContext db, IFinanceModuleApi finance, ILogger<RequestWorkflow> logger)
    : IWorkflowResourceProvider, IWorkflowOutcomeHandler
{
    public const string Type = "Purchase_Request";

    public string ResourceType => Type;

    public static string VersionOf(PurchaseRequest r) => $"{Convert.ToBase64String(r.RowVersion)}|{(r.UpdatedAt ?? r.CreatedAt).UtcTicks}";

    public async Task<Result<WorkflowResourceSnapshot>> GetSnapshotAsync(Guid resourceId, CancellationToken cancellationToken = default)
    {
        var request = await db.PurchaseRequests.AsNoTracking().FirstOrDefaultAsync(r => r.Id == resourceId, cancellationToken);
        if (request is null) return CommonErrors.NotFound(nameof(PurchaseRequest));
        if (!request.IsDraft) return PurchaseErrors.RequestNotDraft;
        var lines = await db.PurchaseRequestLines.AsNoTracking().Where(l => l.PurchaseRequestId == request.Id && l.Quantity > 0).ToListAsync(cancellationToken);
        if (lines.Count == 0) return PurchaseErrors.RequestEmpty;
        var budget = await finance.CheckBudgetAsync(lines.Select(l => new BudgetAmount(l.BudgetLineId!.Value, l.EstimatedAmount)).ToList(), null,
            cancellationToken);
        if (budget.IsFailure) return budget.Error;
        return new WorkflowResourceSnapshot(VersionOf(request), request.CreatedByUserId, lines.Sum(l => l.EstimatedAmount));
    }

    public async Task ApplyAsync(WorkflowCompletion completion, CancellationToken cancellationToken = default)
    {
        var request = await db.PurchaseRequests.FirstOrDefaultAsync(r => r.Id == completion.ResourceId, cancellationToken);
        if (request is null || !request.IsDraft) return;
        if (completion.Outcome == WorkflowOutcome.Rejected) request.Reject();
        else if (completion.Outcome == WorkflowOutcome.Approved && VersionOf(request) == completion.ResourceVersion) request.Approve();
        else
        {
            if (completion.Outcome == WorkflowOutcome.Approved)
                logger.LogWarning("Nhu cầu mua {RequestId} đã đổi sau khi trình (quy trình {InstanceId}).", request.Id, completion.InstanceId);
            return;
        }
        await db.SaveChangesAsync(cancellationToken);
    }
}
