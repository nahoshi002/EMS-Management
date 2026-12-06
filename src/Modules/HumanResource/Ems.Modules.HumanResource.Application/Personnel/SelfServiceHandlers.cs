using System.Security.Cryptography;
using System.Text;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Documents.Contracts;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.HumanResource.Domain;
using Ems.Modules.Platform.Contracts;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ems.Modules.HumanResource.Application.Personnel;

internal sealed class SelfServiceHandlers(IHumanResourceDbContext db, PersonnelAccess access, IDocumentsModuleApi documents, IWorkflowModuleApi workflow) :
    IQueryHandler<GetMyProfileQuery, MyProfileDto>,
    ICommandHandler<CreateMyChangeRequestCommand, EmployeeChangeRequestViewDto>,
    ICommandHandler<UpdateMyChangeRequestCommand, EmployeeChangeRequestViewDto>,
    ICommandHandler<AttachChangeRequestEvidenceCommand, EmployeeChangeRequestViewDto>,
    ICommandHandler<SubmitMyChangeRequestCommand, WorkflowInstanceDto>,
    ICommandHandler<CancelMyChangeRequestCommand, EmployeeChangeRequestViewDto>,
    IQueryHandler<GetChangeRequestQuery, EmployeeChangeRequestViewDto>,
    IQueryHandler<GetChangeRequestEvidenceQuery, DocumentFileContent>,
    IQueryHandler<ListChangeRequestsQuery, IReadOnlyList<EmployeeChangeRequestViewDto>>
{
    public async Task<Result<MyProfileDto>> Handle(GetMyProfileQuery query, CancellationToken cancellationToken)
    {
        if (await access.MyEmployeeAsync(cancellationToken) is not { } me) return ChangeRequestErrors.NoLinkedEmployee;
        var employee = await db.Employees.AsNoTracking().FirstAsync(e => e.Id == me, cancellationToken);
        var assignments = await db.EmployeeAssignments.AsNoTracking().Where(a => a.EmployeeId == me).OrderByDescending(a => a.EffectiveFrom)
            .Select(EmployeeAssignmentMappings.Projection).ToListAsync(cancellationToken);
        var contracts = await db.EmployeeContracts.AsNoTracking()
            .Where(c => c.EmployeeId == me && c.Status != EmployeeContractStatus.Draft && c.Status != EmployeeContractStatus.Pending_Approval)
            .OrderByDescending(c => c.EffectiveFrom).Select(EmployeeContractMappings.Projection).ToListAsync(cancellationToken);
        var decisions = await db.EmployeeDecisions.AsNoTracking().Where(d => d.EmployeeId == me && d.Status == EmployeeDecisionStatus.Approved)
            .OrderByDescending(d => d.EffectiveDate).Select(EmployeeDecisionMappings.Projection).ToListAsync(cancellationToken);
        var credentials = await db.EmployeeCredentials.AsNoTracking().Where(c => c.EmployeeId == me).OrderByDescending(c => c.ValidFrom)
            .Select(EmployeeCredentialMappings.Projection).ToListAsync(cancellationToken);
        var probations = await db.EmployeeProbations.AsNoTracking().Where(p => p.EmployeeId == me).OrderByDescending(p => p.StartDate)
            .Select(EmployeeProbationMappings.Projection).ToListAsync(cancellationToken);
        var requests = await db.EmployeeChangeRequests.AsNoTracking().Where(r => r.EmployeeId == me).OrderByDescending(r => r.CreatedAt)
            .ToListAsync(cancellationToken);
        // Hồ sơ của chính mình: thấy cả số CCCD của mình (để đề nghị sửa đúng).
        return new MyProfileDto(employee.ToDto(), assignments, contracts, decisions, credentials, probations,
            await ViewsAsync(requests, ownerView: true, cancellationToken));
    }

    public async Task<Result<EmployeeChangeRequestViewDto>> Handle(CreateMyChangeRequestCommand command, CancellationToken cancellationToken)
    {
        if (await access.MyEmployeeAsync(cancellationToken) is not { } me) return ChangeRequestErrors.NoLinkedEmployee;
        if (await db.EmployeeChangeRequests.AnyAsync(r => r.EmployeeId == me && (r.Status == EmployeeChangeRequestStatus.Draft
                                                                                 || r.Status == EmployeeChangeRequestStatus.Pending_Approval), cancellationToken))
            return ChangeRequestErrors.OtherPending;
        var employee = await db.Employees.AsNoTracking().FirstAsync(e => e.Id == me, cancellationToken);
        var items = Diff(employee, command.Changes);
        if (items.Count == 0) return ChangeRequestErrors.NoChange;
        var request = EmployeeChangeRequest.Create(access.CompanyId, me, items, command.Reason);
        db.EmployeeChangeRequests.Add(request);
        await db.SaveChangesAsync(cancellationToken);
        return await ViewAsync(request, ownerView: true, cancellationToken);
    }

    public async Task<Result<EmployeeChangeRequestViewDto>> Handle(UpdateMyChangeRequestCommand command, CancellationToken cancellationToken)
    {
        var loaded = await OwnDraftAsync(command.Id, command.RowVersion, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        // Đề nghị do hệ thống lập (xác thực CCCD, tài khoản nhận lương) không sửa thành đề nghị thường – hủy rồi lập lại.
        if (await db.EmployeeIdentityChecks.AnyAsync(c => c.EmployeeChangeRequestId == command.Id, cancellationToken)
            || await db.EmployeeBankAccounts.AnyAsync(a => a.EmployeeChangeRequestId == command.Id, cancellationToken))
            return ChangeRequestErrors.Locked;
        var employee = await db.Employees.AsNoTracking().FirstAsync(e => e.Id == loaded.Value.EmployeeId, cancellationToken);
        var items = Diff(employee, command.Changes);
        if (items.Count == 0) return ChangeRequestErrors.NoChange;
        loaded.Value.Set(items, command.Reason);
        await db.SaveChangesAsync(cancellationToken);
        return await ViewAsync(loaded.Value, ownerView: true, cancellationToken);
    }

    public async Task<Result<EmployeeChangeRequestViewDto>> Handle(AttachChangeRequestEvidenceCommand command, CancellationToken cancellationToken)
    {
        var loaded = await OwnDraftAsync(command.Id, null, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var request = loaded.Value;
        var created = await documents.CreateSystemEvidenceAsync("Chứng từ đề nghị sửa thông tin nhân viên", command.FileName, command.Content,
            ChangeRequestWorkflow.Type, request.Id, cancellationToken);
        if (created.IsFailure) return created.Error;
        request.AttachEvidence(created.Value.Id);
        await db.SaveChangesAsync(cancellationToken);
        return await ViewAsync(request, ownerView: true, cancellationToken);
    }

    public async Task<Result<WorkflowInstanceDto>> Handle(SubmitMyChangeRequestCommand command, CancellationToken cancellationToken)
    {
        var loaded = await OwnDraftAsync(command.Id, null, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var request = loaded.Value;
        request.Submit();
        await db.SaveChangesAsync(cancellationToken);
        Result<WorkflowInstanceDto> submitted;
        try
        {
            submitted = await workflow.SubmitAsync(ChangeRequestWorkflow.Type, request.Id, cancellationToken);
        }
        catch
        {
            request.ReturnToDraft();
            await db.SaveChangesAsync(CancellationToken.None);
            throw;
        }
        if (submitted.IsFailure)
        {
            request.ReturnToDraft();
            await db.SaveChangesAsync(CancellationToken.None);
        }
        return submitted;
    }

    public async Task<Result<EmployeeChangeRequestViewDto>> Handle(CancelMyChangeRequestCommand command, CancellationToken cancellationToken)
    {
        var loaded = await OwnDraftAsync(command.Id, command.RowVersion, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        loaded.Value.Cancel();
        // Xác thực CCCD đi kèm (2026-12-06) hủy theo đề nghị.
        var check = await db.EmployeeIdentityChecks.FirstOrDefaultAsync(c => c.EmployeeChangeRequestId == loaded.Value.Id, cancellationToken);
        check?.Cancel();
        // Tài khoản nhận lương đi kèm (2026-12-06) hủy theo đề nghị.
        var account = await db.EmployeeBankAccounts.FirstOrDefaultAsync(a => a.EmployeeChangeRequestId == loaded.Value.Id, cancellationToken);
        if (account is { Status: EmployeeBankAccountStatus.Pending }) account.Cancel();
        await db.SaveChangesAsync(cancellationToken);
        return await ViewAsync(loaded.Value, ownerView: true, cancellationToken);
    }

    public async Task<Result<EmployeeChangeRequestViewDto>> Handle(GetChangeRequestQuery query, CancellationToken cancellationToken)
    {
        var visible = await VisibleAsync(query.Id, cancellationToken);
        return visible.IsFailure ? visible.Error : await ViewAsync(visible.Value.Request, visible.Value.Own, cancellationToken);
    }

    public async Task<Result<DocumentFileContent>> Handle(GetChangeRequestEvidenceQuery query, CancellationToken cancellationToken)
    {
        var visible = await VisibleAsync(query.Id, cancellationToken);
        if (visible.IsFailure) return visible.Error;
        if (visible.Value.Request.EvidenceDocumentVersionId is not { } versionId) return CommonErrors.NotFound("Evidence");
        // Đọc thay người dùng (người lập hoặc người xem được hồ sơ nhân viên đã kiểm tra ở trên); DOC ghi Audit_Log lượt đọc.
        var file = await documents.ReadVersionForSystemAsync(versionId, "FR-HR-008 xem chứng từ đề nghị sửa thông tin", cancellationToken);
        return file is null ? CommonErrors.NotFound("Evidence") : file;
    }

    public async Task<Result<IReadOnlyList<EmployeeChangeRequestViewDto>>> Handle(ListChangeRequestsQuery query, CancellationToken cancellationToken)
    {
        var employees = await access.EmployeeIdsAsync(HumanResourcePermissions.Employee.Read, cancellationToken);
        var items = await db.EmployeeChangeRequests.AsNoTracking().Where(r => employees.Contains(r.EmployeeId))
            .Where(r => query.EmployeeId == null || r.EmployeeId == query.EmployeeId)
            .Where(r => query.Status == null || r.Status == query.Status)
            .OrderByDescending(r => r.CreatedAt).Take(500).ToListAsync(cancellationToken);
        var me = await access.MyEmployeeAsync(cancellationToken);
        var own = items.Where(r => r.EmployeeId == me).ToList();
        var others = items.Where(r => r.EmployeeId != me).ToList();
        var views = (await ViewsAsync(own, true, cancellationToken)).Concat(await ViewsAsync(others, false, cancellationToken))
            .OrderByDescending(v => v.Request.CreatedAt).ToList();
        return views;
    }

    /// <summary>So với hồ sơ hiện tại: chỉ giữ trường thật sự đổi; giá trị cũ lấy từ hồ sơ.</summary>
    private static List<ChangeItem> Diff(Employee employee, IReadOnlyDictionary<string, string?> changes) =>
        changes.Select(kv => new ChangeItem(kv.Key, employee.CurrentValue(kv.Key), ChangeValueRules.Normalize(kv.Value)))
            .Where(i => !string.Equals(i.OldValue ?? "", i.NewValue ?? "", StringComparison.Ordinal))
            .OrderBy(i => i.Field, StringComparer.Ordinal).ToList();

    private async Task<Result<EmployeeChangeRequest>> OwnDraftAsync(Guid id, byte[]? rowVersion, CancellationToken cancellationToken)
    {
        var request = await db.EmployeeChangeRequests.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
        if (request is null) return CommonErrors.NotFound(nameof(EmployeeChangeRequest));
        if (await access.MyEmployeeAsync(cancellationToken) != request.EmployeeId) return ChangeRequestErrors.NotOwnRequest;
        if (rowVersion is not null)
        {
            var version = db.CheckAndTrackVersion(request, rowVersion);
            if (version.IsFailure) return version.Error;
        }
        return request.IsDraft ? request : ChangeRequestErrors.Locked;
    }

    private async Task<Result<(EmployeeChangeRequest Request, bool Own)>> VisibleAsync(Guid id, CancellationToken cancellationToken)
    {
        var request = await db.EmployeeChangeRequests.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
        if (request is null) return CommonErrors.NotFound(nameof(EmployeeChangeRequest));
        if (await access.MyEmployeeAsync(cancellationToken) == request.EmployeeId) return (request, true);
        return await access.CanSeeEmployeeAsync(HumanResourcePermissions.Employee.Read, request.EmployeeId, cancellationToken)
            ? (request, false)
            : CommonErrors.NotFound(nameof(EmployeeChangeRequest));
    }

    private async Task<EmployeeChangeRequestViewDto> ViewAsync(EmployeeChangeRequest request, bool ownerView, CancellationToken cancellationToken) =>
        (await ViewsAsync([request], ownerView, cancellationToken))[0];

    /// <summary>Số CCCD (FR-IAM-005) chỉ hiện cho chính nhân viên hoặc người có HR.Employee.Identity.</summary>
    private async Task<IReadOnlyList<EmployeeChangeRequestViewDto>> ViewsAsync(IReadOnlyList<EmployeeChangeRequest> requests, bool ownerView,
        CancellationToken cancellationToken)
    {
        if (requests.Count == 0) return [];
        var showIdentity = ownerView || await access.HasAsync(HumanResourcePermissions.Employee.Identity, cancellationToken);
        var employeeIds = requests.Select(r => r.EmployeeId).Distinct().ToList();
        var employees = await db.Employees.AsNoTracking().Where(e => employeeIds.Contains(e.Id))
            .ToDictionaryAsync(e => e.Id, e => (e.Code, e.Name), cancellationToken);
        var versions = await documents.GetVersionsAsync(requests.Where(r => r.EvidenceDocumentVersionId != null)
            .Select(r => r.EvidenceDocumentVersionId!.Value).ToList(), cancellationToken);
        var requestIds = requests.Select(r => r.Id).ToList();
        var identityChecks = (await db.EmployeeIdentityChecks.AsNoTracking().Where(c => requestIds.Contains(c.EmployeeChangeRequestId))
            .Select(c => c.EmployeeChangeRequestId).ToListAsync(cancellationToken)).ToHashSet();
        var bankAccounts = (await db.EmployeeBankAccounts.AsNoTracking().Where(a => requestIds.Contains(a.EmployeeChangeRequestId))
            .Select(a => a.EmployeeChangeRequestId).ToListAsync(cancellationToken)).ToHashSet();
        return requests.Select(r =>
        {
            var (code, name) = employees.GetValueOrDefault(r.EmployeeId, ("", ""));
            var items = r.GetItems().Select(i => i.Field == ChangeFields.IdentityNumber && !showIdentity
                    ? new ChangeItemDto(i.Field, Mask(i.OldValue), Mask(i.NewValue))
                    : new ChangeItemDto(i.Field, i.OldValue, i.NewValue)).ToList();
            var evidence = r.EvidenceDocumentVersionId is { } v && versions.TryGetValue(v, out var info) ? info.FileName : null;
            return new EmployeeChangeRequestViewDto(r.ToDto(), code, name, items, r.NeedsEvidence, evidence, identityChecks.Contains(r.Id),
                bankAccounts.Contains(r.Id));
        }).ToList();
    }

    private static string? Mask(string? value) => value is null ? null : "••••••";
}

/// <summary>
/// Đề nghị sửa thông tin là hồ sơ nguồn SYS (Resource_Type "Employee_Change_Request"). Người lập (nhân viên) không tự duyệt (BR-WF-01).
/// Duyệt → áp vào hồ sơ gốc, chốt giá trị cũ tại lúc áp (UAT-024), ghi Audit_Log; khác → trả về nháp.
/// </summary>
internal sealed class ChangeRequestWorkflow(IHumanResourceDbContext db, ILogger<ChangeRequestWorkflow> logger, TimeProvider clock)
    : IWorkflowResourceProvider, IWorkflowOutcomeHandler
{
    public const string Type = "Employee_Change_Request";

    public string ResourceType => Type;

    private static string VersionOf(EmployeeChangeRequest r) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
        string.Join("|", r.Id, r.EmployeeId, r.Changes, r.Reason, r.EvidenceDocumentVersionId))));

    public async Task<Result<WorkflowResourceSnapshot>> GetSnapshotAsync(Guid resourceId, CancellationToken cancellationToken = default)
    {
        var request = await db.EmployeeChangeRequests.AsNoTracking().FirstOrDefaultAsync(r => r.Id == resourceId, cancellationToken);
        if (request is null) return CommonErrors.NotFound(nameof(EmployeeChangeRequest));
        if (request.Status != EmployeeChangeRequestStatus.Pending_Approval) return ChangeRequestErrors.Locked;
        return new WorkflowResourceSnapshot(VersionOf(request), request.CreatedByUserId, null);
    }

    public async Task ApplyAsync(WorkflowCompletion completion, CancellationToken cancellationToken = default)
    {
        var request = await db.EmployeeChangeRequests.FirstOrDefaultAsync(r => r.Id == completion.ResourceId, cancellationToken);
        if (request is null || request.Status != EmployeeChangeRequestStatus.Pending_Approval) return;
        if (completion.Outcome != WorkflowOutcome.Approved || VersionOf(request) != completion.ResourceVersion)
        {
            if (completion.Outcome == WorkflowOutcome.Approved)
                logger.LogWarning("Đề nghị sửa thông tin {RequestId} đổi sau khi trình (quy trình {InstanceId}): trả về nháp.", request.Id,
                    completion.InstanceId);
            request.ReturnToDraft();
            await db.SaveChangesAsync(cancellationToken);
            return;
        }
        var employee = await db.Employees.FirstAsync(e => e.Id == request.EmployeeId, cancellationToken);
        // Mục "BankAccount" không phải trường hồ sơ: giữ nguyên nội dung (đã che), áp bằng tài khoản nhận lương đi kèm bên dưới.
        var applied = request.GetItems().Select(i => i.Field == ChangeFields.BankAccount ? i : new ChangeItem(i.Field, employee.CurrentValue(i.Field), i.NewValue))
            .ToList();
        foreach (var item in applied.Where(i => i.Field != ChangeFields.BankAccount)) employee.ApplyChange(item.Field, item.NewValue);
        request.Approve(applied);
        // Tài khoản nhận lương (2026-12-06, B3): tài khoản mới dùng ngay; tài khoản đang dùng trước đó ngừng dùng (không xóa).
        var account = await db.EmployeeBankAccounts.FirstOrDefaultAsync(a => a.EmployeeChangeRequestId == request.Id, cancellationToken);
        if (account is { Status: EmployeeBankAccountStatus.Pending })
        {
            var now = clock.GetUtcNow();
            foreach (var old in await db.EmployeeBankAccounts.Where(a => a.EmployeeId == request.EmployeeId && a.Status == EmployeeBankAccountStatus.Active)
                         .ToListAsync(cancellationToken))
                old.Deactivate(now);
            account.Activate(now);
        }
        // Xác thực CCCD đi kèm (2026-12-06): đề nghị được duyệt → thẻ đã xác thực.
        var check = await db.EmployeeIdentityChecks.FirstOrDefaultAsync(c => c.EmployeeChangeRequestId == request.Id, cancellationToken);
        if (check is { Status: EmployeeIdentityCheckStatus.Pending }) check.Verify(clock.GetUtcNow());
        // Audit_Log: trường đã đổi (không ghi số CCCD ra nhật ký – trường hạn chế FR-IAM-005).
        db.RecordAccess(nameof(Employee), employee.Id, "Self_Service_Change",
            new { request = request.Id, fields = applied.Select(a => a.Field).ToList() });
        await db.SaveChangesAsync(cancellationToken);
    }
}
