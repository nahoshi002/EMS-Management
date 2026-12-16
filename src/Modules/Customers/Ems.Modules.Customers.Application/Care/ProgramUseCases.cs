using Ems.SharedKernel.Localization;
using System.Security.Cryptography;
using System.Text;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Communication.Contracts;
using Ems.Modules.Customers.Contracts;
using Ems.Modules.Customers.Domain;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.Purchase.Contracts;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Ems.Modules.Customers.Application.Care;

// Chăm sóc khách hàng (chốt 2026-11-14): phân nhóm khách hàng động; chương trình chăm sóc tự động – sinh nhật, định kỳ theo nhóm, hỏi thăm sau khi đóng hồ
// sơ khiếu nại – gửi tin theo mẫu (Email/SMS/Zalo, chỉ người đã đồng ý) hoặc tạo việc chăm sóc; nội dung duyệt qua SYS "Care_Program" trước khi chạy.

/// <summary>Cấu hình "Crm:CareProgram".</summary>
public sealed class CareProgramOptions
{
    public bool Enabled { get; set; } = true;
    public int IntervalMinutes { get; set; } = 60;
}

[RequirePermission(CustomerPermissions.CustomerRead)]
public sealed record ListSegmentRulesQuery : IQuery<IReadOnlyList<SegmentRuleViewDto>>;

[RequirePermission(CustomerPermissions.CustomerRead)]
public sealed record PreviewSegmentQuery(Guid Id) : IQuery<IReadOnlyList<SegmentMemberDto>>;

[RequirePermission(CustomerPermissions.CareProgramManage)]
public sealed record SaveSegmentRuleCommand(Guid? Id, byte[]? RowVersion, string Code, string Name, string? Segment, int? NoInteractionDays,
    bool? BirthdayThisMonth, bool? HasOpenCareTask, bool Active) : ICommand<SegmentRuleViewDto>;

[RequirePermission(CustomerPermissions.CustomerRead)]
public sealed record ListCareProgramsQuery : IQuery<IReadOnlyList<CareProgramDto>>;

[RequirePermission(CustomerPermissions.CareProgramManage)]
/// <param name="ZaloTemplateId">Mẫu ZBS – bắt buộc khi <paramref name="Channel"/> = Zalo_Template (tin mẫu qua số điện thoại, tính phí – 2026-11-23).</param>
public sealed record SaveCareProgramCommand(Guid? Id, byte[]? RowVersion, string Code, string Name, string Trigger, Guid? SegmentRuleId, string Channel,
    string? Subject, string MessageTemplate, int OffsetDays, int? IntervalDays, Guid? ZaloTemplateId = null) : ICommand<CareProgramDto>;

[RequirePermission(CustomerPermissions.CareProgramSubmit)]
public sealed record SubmitCareProgramCommand(Guid Id) : ICommand<WorkflowInstanceDto>;

[RequirePermission(CustomerPermissions.CareProgramManage)]
public sealed record SetCareProgramRunningCommand(Guid Id, byte[] RowVersion, bool Running) : ICommand<CareProgramDto>;

[RequirePermission(CustomerPermissions.CustomerRead)]
public sealed record ListCareProgramRunsQuery(Guid ProgramId) : IQuery<IReadOnlyList<CareProgramRunViewDto>>;

internal sealed class SaveProgramValidator : AbstractValidator<SaveCareProgramCommand>
{
    public SaveProgramValidator()
    {
        RuleFor(x => x.Code).RequiredText(30);
        RuleFor(x => x.Name).RequiredText(200);
        RuleFor(x => x.Trigger).IsEnumName(typeof(CareProgramTrigger), caseSensitive: true);
        RuleFor(x => x.Channel).IsEnumName(typeof(CareProgramChannel), caseSensitive: true);
        RuleFor(x => x.MessageTemplate).RequiredText(2000);
    }
}

internal sealed class SaveSegmentValidator : AbstractValidator<SaveSegmentRuleCommand>
{
    public SaveSegmentValidator()
    {
        RuleFor(x => x.Code).RequiredText(30);
        RuleFor(x => x.Name).RequiredText(200);
    }
}

/// <summary>Đánh giá nhóm động: khách hàng Active thỏa mọi điều kiện, người liên hệ đang dùng của họ.</summary>
public sealed class SegmentEvaluator(ICustomersDbContext db, IPurchaseModuleApi partners, TimeProvider clock)
{
    public async Task<IReadOnlyList<SegmentMemberDto>> MembersAsync(SegmentDefinition rule, CancellationToken cancellationToken)
    {
        var customers = await db.Customers.AsNoTracking().Where(c => c.Status == CustomerStatus.Active)
            .Where(c => rule.Segment == null || c.Segment == rule.Segment).ToListAsync(cancellationToken);
        if (rule.NoInteractionDays is { } days)
        {
            var since = clock.GetUtcNow().AddDays(-days);
            var recent = (await db.Interactions.AsNoTracking().Where(i => i.OccurredAt >= since).Select(i => i.CustomerId).Distinct().ToListAsync(cancellationToken)).ToHashSet();
            customers = customers.Where(c => !recent.Contains(c.Id)).ToList();
        }
        if (rule.HasOpenCareTask == true)
        {
            var open = (await db.CustomerCareTasks.AsNoTracking().Where(t => t.Status == CustomerCareTaskStatus.Open).Select(t => t.CustomerId).Distinct()
                .ToListAsync(cancellationToken)).ToHashSet();
            customers = customers.Where(c => open.Contains(c.Id)).ToList();
        }
        var byPartner = customers.ToDictionary(c => c.PartnerId);
        var partnerIds = byPartner.Keys.ToList();
        var contacts = await db.Contacts.AsNoTracking().Where(c => partnerIds.Contains(c.PartnerId) && c.Status == ContactStatus.Active).ToListAsync(cancellationToken);
        if (rule.BirthdayThisMonth == true)
        {
            var month = clock.GetLocalToday().Month;
            var ids = contacts.Select(c => c.Id).ToList();
            var born = (await db.ContactDetails.AsNoTracking().Where(d => ids.Contains(d.ContactId) && d.BirthDate != null).ToListAsync(cancellationToken))
                .Where(d => d.BirthDate!.Value.Month == month).Select(d => d.ContactId).ToHashSet();
            contacts = contacts.Where(c => born.Contains(c.Id)).ToList();
        }
        var names = await partners.GetPartnerProfilesAsync(partnerIds, cancellationToken);
        return contacts.Select(c => new SegmentMemberDto(byPartner[c.PartnerId].Id, names.GetValueOrDefault(c.PartnerId)?.Name ?? "", c.Id, c.Name, c.Email, c.Phone))
            .OrderBy(m => m.CustomerName).ThenBy(m => m.ContactName).ToList();
    }
}

internal sealed class ProgramHandlers(
    ICustomersDbContext db,
    ICurrentUser currentUser,
    SegmentEvaluator segments,
    IWorkflowModuleApi workflow,
    IModuleTransaction transaction,
    IPurchaseModuleApi partners,
    IZaloOaDirectory zalo) :
    IQueryHandler<ListSegmentRulesQuery, IReadOnlyList<SegmentRuleViewDto>>,
    IQueryHandler<PreviewSegmentQuery, IReadOnlyList<SegmentMemberDto>>,
    ICommandHandler<SaveSegmentRuleCommand, SegmentRuleViewDto>,
    IQueryHandler<ListCareProgramsQuery, IReadOnlyList<CareProgramDto>>,
    ICommandHandler<SaveCareProgramCommand, CareProgramDto>,
    ICommandHandler<SubmitCareProgramCommand, WorkflowInstanceDto>,
    ICommandHandler<SetCareProgramRunningCommand, CareProgramDto>,
    IQueryHandler<ListCareProgramRunsQuery, IReadOnlyList<CareProgramRunViewDto>>
{
    public async Task<Result<IReadOnlyList<SegmentRuleViewDto>>> Handle(ListSegmentRulesQuery query, CancellationToken cancellationToken) =>
        (await db.CustomerSegmentRules.AsNoTracking().OrderBy(r => r.Code).ToListAsync(cancellationToken)).Select(View).ToList();

    public async Task<Result<IReadOnlyList<SegmentMemberDto>>> Handle(PreviewSegmentQuery query, CancellationToken cancellationToken)
    {
        var rule = await db.CustomerSegmentRules.AsNoTracking().FirstOrDefaultAsync(r => r.Id == query.Id, cancellationToken);
        return rule is null ? CommonErrors.NotFound(nameof(CustomerSegmentRule)) : Result.Success(await segments.MembersAsync(rule.Parsed, cancellationToken));
    }

    public async Task<Result<SegmentRuleViewDto>> Handle(SaveSegmentRuleCommand command, CancellationToken cancellationToken)
    {
        var definition = new SegmentDefinition(string.IsNullOrWhiteSpace(command.Segment) ? null : command.Segment.Trim(), command.NoInteractionDays,
            command.BirthdayThisMonth == true ? true : null, command.HasOpenCareTask == true ? true : null);
        CustomerSegmentRule rule;
        if (command.Id is { } id)
        {
            rule = (await db.CustomerSegmentRules.FirstOrDefaultAsync(r => r.Id == id, cancellationToken))!;
            if (rule is null) return CommonErrors.NotFound(nameof(CustomerSegmentRule));
            var version = db.CheckAndTrackVersion(rule, command.RowVersion ?? []);
            if (version.IsFailure) return version.Error;
            rule.Update(command.Name, definition);
            rule.SetActive(command.Active);
        }
        else
        {
            if (await db.CustomerSegmentRules.AnyAsync(r => r.Code == command.Code.Trim(), cancellationToken)) return Error.Conflict("CRM_SEGMENT_EXISTS", "Mã nhóm đã tồn tại.");
            db.CustomerSegmentRules.Add(rule = CustomerSegmentRule.Create(currentUser.CompanyId, command.Code, command.Name, definition));
        }
        await db.SaveChangesAsync(cancellationToken);
        return View(rule);
    }

    public async Task<Result<IReadOnlyList<CareProgramDto>>> Handle(ListCareProgramsQuery query, CancellationToken cancellationToken) =>
        await db.CarePrograms.AsNoTracking().OrderBy(p => p.Code).Select(CareProgramMappings.Projection).ToListAsync(cancellationToken);

    public async Task<Result<CareProgramDto>> Handle(SaveCareProgramCommand command, CancellationToken cancellationToken)
    {
        var trigger = Enum.Parse<CareProgramTrigger>(command.Trigger);
        var channel = Enum.Parse<CareProgramChannel>(command.Channel);
        if (command.SegmentRuleId is { } segmentId && !await db.CustomerSegmentRules.AnyAsync(r => r.Id == segmentId, cancellationToken))
            return CommonErrors.ReferenceNotFound(nameof(CustomerSegmentRule), "segmentRuleId");
        // Mẫu ZBS thuộc phân hệ EML (không khóa ngoại): kiểm tồn tại và dùng được ở tầng ứng dụng (quy tắc 11).
        if (channel == CareProgramChannel.Zalo_Template)
        {
            if (command.ZaloTemplateId is not { } templateId) return CareErrors.ZaloTemplateRequired;
            var option = (await zalo.ListTemplatesAsync(cancellationToken)).FirstOrDefault(t => t.Id == templateId);
            if (option is null) return CommonErrors.ReferenceNotFound("Zalo_Template", "zaloTemplateId");
            if (!option.Usable) return CareErrors.ZaloTemplateNotUsable;
        }
        CareProgram program;
        if (command.Id is { } id)
        {
            program = (await db.CarePrograms.FirstOrDefaultAsync(p => p.Id == id, cancellationToken))!;
            if (program is null) return CommonErrors.NotFound(nameof(CareProgram));
            var version = db.CheckAndTrackVersion(program, command.RowVersion ?? []);
            if (version.IsFailure) return version.Error;
            if (program.Status == CareProgramStatus.Pending_Approval) return Error.Conflict("CRM_PROGRAM_PENDING", "Chương trình đang chờ duyệt: chưa sửa được.");
            program.Update(command.Name, trigger, command.SegmentRuleId, channel, command.Subject, command.MessageTemplate, command.OffsetDays, command.IntervalDays,
                command.ZaloTemplateId);
        }
        else
        {
            if (await db.CarePrograms.AnyAsync(p => p.Code == command.Code.Trim(), cancellationToken)) return Error.Conflict("CRM_PROGRAM_EXISTS", "Mã chương trình đã tồn tại.");
            db.CarePrograms.Add(program = CareProgram.Create(currentUser.CompanyId, command.Code, command.Name, trigger, command.SegmentRuleId, channel,
                command.Subject, command.MessageTemplate, command.OffsetDays, command.IntervalDays, command.ZaloTemplateId));
        }
        await db.SaveChangesAsync(cancellationToken);
        return program.ToDto();
    }

    public async Task<Result<WorkflowInstanceDto>> Handle(SubmitCareProgramCommand command, CancellationToken cancellationToken)
    {
        var program = await db.CarePrograms.FirstOrDefaultAsync(p => p.Id == command.Id, cancellationToken);
        if (program is null) return CommonErrors.NotFound(nameof(CareProgram));
        if (program.Status != CareProgramStatus.Draft) return CareErrors.ProgramNotDraft;
        program.Submit();
        // Lưu + trình duyệt trong một giao dịch (rà soát luồng B2).
        var submitted = await transaction.SaveAndRunAsync(db, () => workflow.SubmitAsync(CareProgramWorkflow.Type, program.Id, cancellationToken), cancellationToken);
        if (submitted.IsFailure)
        {
            // Giao dịch đã hoàn tác; đưa bản đang theo dõi về Nháp cho khớp CSDL.
            program.ReturnToDraft();
            await db.SaveChangesAsync(CancellationToken.None);
        }
        return submitted;
    }

    public async Task<Result<CareProgramDto>> Handle(SetCareProgramRunningCommand command, CancellationToken cancellationToken)
    {
        var program = await db.CarePrograms.FirstOrDefaultAsync(p => p.Id == command.Id, cancellationToken);
        if (program is null) return CommonErrors.NotFound(nameof(CareProgram));
        var version = db.CheckAndTrackVersion(program, command.RowVersion);
        if (version.IsFailure) return version.Error;
        if (command.Running) program.Resume();
        else program.Pause();
        await db.SaveChangesAsync(cancellationToken);
        return program.ToDto();
    }

    public async Task<Result<IReadOnlyList<CareProgramRunViewDto>>> Handle(ListCareProgramRunsQuery query, CancellationToken cancellationToken)
    {
        var runs = await db.CareProgramRuns.AsNoTracking().Where(r => r.CareProgramId == query.ProgramId).OrderByDescending(r => r.DueOn).ThenByDescending(r => r.CreatedAt)
            .Take(500).ToListAsync(cancellationToken);
        var contactIds = runs.Select(r => r.ContactId).Distinct().ToList();
        var contacts = await db.Contacts.AsNoTracking().Where(c => contactIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, cancellationToken);
        var names = await partners.GetPartnerProfilesAsync(contacts.Values.Select(c => c.PartnerId).Distinct().ToList(), cancellationToken);
        return runs.Select(r => new CareProgramRunViewDto(r.ToDto() with { Detail = LocalizedText.Render(r.Detail) }, contacts.GetValueOrDefault(r.ContactId)?.Name ?? "",
            contacts.TryGetValue(r.ContactId, out var c) ? names.GetValueOrDefault(c.PartnerId)?.Name ?? "" : "")).ToList();
    }

    private static SegmentRuleViewDto View(CustomerSegmentRule r)
    {
        var d = r.Parsed;
        return new SegmentRuleViewDto(r.ToDto(), d.Segment, d.NoInteractionDays, d.BirthdayThisMonth, d.HasOpenCareTask);
    }
}

/// <summary>Chương trình chăm sóc là hồ sơ nguồn SYS ("Care_Program"): duyệt nội dung → Active; từ chối/trả → Draft. Phiên bản = mã băm nội dung + điều kiện.</summary>
internal sealed class CareProgramWorkflow(ICustomersDbContext db) : IWorkflowResourceProvider, IWorkflowOutcomeHandler
{
    public const string Type = "Care_Program";

    public string ResourceType => Type;

    private static string VersionOf(CareProgram p) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
        $"{p.Id:N}|{p.Trigger}|{p.CustomerSegmentRuleId}|{p.Channel}|{p.ZaloTemplateId}|{p.Subject}|{p.MessageTemplate}|{p.OffsetDays}|{p.IntervalDays}")));

    public async Task<Result<WorkflowResourceSnapshot>> GetSnapshotAsync(Guid resourceId, CancellationToken cancellationToken = default)
    {
        var program = await db.CarePrograms.AsNoTracking().FirstOrDefaultAsync(p => p.Id == resourceId, cancellationToken);
        if (program is null) return CommonErrors.NotFound(nameof(CareProgram));
        if (program.Status != CareProgramStatus.Pending_Approval) return CareErrors.ProgramNotDraft;
        return new WorkflowResourceSnapshot(VersionOf(program), program.UpdatedByUserId ?? program.CreatedByUserId, null);
    }

    public async Task ApplyAsync(WorkflowCompletion completion, CancellationToken cancellationToken = default)
    {
        var program = await db.CarePrograms.FirstOrDefaultAsync(p => p.Id == completion.ResourceId, cancellationToken);
        if (program is null || program.Status != CareProgramStatus.Pending_Approval) return;
        if (completion.Outcome == WorkflowOutcome.Approved && VersionOf(program) == completion.ResourceVersion) program.Approve();
        else program.ReturnToDraft();
        await db.SaveChangesAsync(cancellationToken);
    }
}

internal sealed class CareProgramResourceAccess(ICustomersDbContext db, IPermissionService permissions) : IResourceAccessProvider
{
    public string ResourceType => CareProgramWorkflow.Type;

    public Task<bool> ExistsAsync(Guid resourceId, CancellationToken cancellationToken = default) => db.CarePrograms.AnyAsync(p => p.Id == resourceId, cancellationToken);

    public async Task<bool> CanReadAsync(Guid resourceId, CancellationToken cancellationToken = default) =>
        await permissions.HasPermissionAsync(CustomerPermissions.CustomerRead, cancellationToken) && await ExistsAsync(resourceId, cancellationToken);
}

/// <summary>
/// Bộ chạy chương trình chăm sóc (Worker, từng công ty): lên lịch lần chạy theo sự kiện (sinh nhật trước N ngày, định kỳ theo nhóm), rồi thực hiện các lần
/// chạy đến hạn của chương trình đang chạy – gửi tin (chỉ người đã đồng ý) hoặc tạo việc chăm sóc cho người phụ trách. Khóa lần chạy chống gửi trùng.
/// </summary>
public sealed class CareProgramEngine(ICustomersDbContext db, ICurrentUser currentUser, SegmentEvaluator segments, CareMessaging messaging, SurveyLinks surveys,
    IPurchaseModuleApi partners, TimeProvider clock, ILogger<CareProgramEngine> logger)
{
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var today = clock.GetLocalToday();
        var programs = await db.CarePrograms.AsNoTracking().Where(p => p.Status == CareProgramStatus.Active).ToListAsync(cancellationToken);
        foreach (var program in programs)
        {
            if (program.Trigger == CareProgramTrigger.Birthday) await ScheduleBirthdaysAsync(program, today, cancellationToken);
            else if (program.Trigger == CareProgramTrigger.Segment_Periodic && program.CustomerSegmentRuleId is { } segmentId && program.IntervalDays is { } interval)
            {
                var rule = await db.CustomerSegmentRules.AsNoTracking().FirstOrDefaultAsync(r => r.Id == segmentId && r.Status == CustomerSegmentRuleStatus.Active,
                    cancellationToken);
                if (rule is not null)
                    await ScheduleAsync(program, (await segments.MembersAsync(rule.Parsed, cancellationToken)).Select(m => m.ContactId), $"P{today.DayNumber / interval}",
                        today, cancellationToken);
            }
        }
        await db.SaveChangesAsync(cancellationToken);
        return await ExecuteDueAsync(today, programs.ToDictionary(p => p.Id), cancellationToken);
    }

    /// <summary>Lên lịch hỏi thăm sau khi đóng hồ sơ khiếu nại cho người liên hệ đang dùng của khách hàng.</summary>
    public async Task CaseClosedAsync(Guid customerId, Guid caseId, CancellationToken cancellationToken)
    {
        var customer = await db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == customerId, cancellationToken);
        if (customer is null) return;
        var today = clock.GetLocalToday();
        var contacts = await db.Contacts.AsNoTracking().Where(c => c.PartnerId == customer.PartnerId && c.Status == ContactStatus.Active).Select(c => c.Id)
            .ToListAsync(cancellationToken);
        foreach (var program in await db.CarePrograms.AsNoTracking().Where(p => p.Status == CareProgramStatus.Active && p.Trigger == CareProgramTrigger.Case_Closed)
                     .ToListAsync(cancellationToken))
            await ScheduleAsync(program, await WithinSegmentAsync(program, contacts, cancellationToken), $"CASE:{caseId:N}", today.AddDays(program.OffsetDays),
                cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task ScheduleBirthdaysAsync(CareProgram program, DateOnly today, CancellationToken cancellationToken)
    {
        var target = today.AddDays(program.OffsetDays);
        var details = (await db.ContactDetails.AsNoTracking().Where(d => d.BirthDate != null).ToListAsync(cancellationToken))
            .Where(d => d.BirthDate!.Value.Month == target.Month && d.BirthDate.Value.Day == target.Day).Select(d => d.ContactId).ToList();
        await ScheduleAsync(program, await WithinSegmentAsync(program, details, cancellationToken), $"BD{target.Year}", today, cancellationToken);
    }

    /// <summary>Chương trình gắn nhóm động chỉ áp cho thành viên hiện tại của nhóm; nhóm đã ngừng → không ai.</summary>
    private async Task<IReadOnlyList<Guid>> WithinSegmentAsync(CareProgram program, IReadOnlyList<Guid> contactIds, CancellationToken cancellationToken)
    {
        if (program.CustomerSegmentRuleId is not { } segmentId || contactIds.Count == 0) return contactIds;
        var rule = await db.CustomerSegmentRules.AsNoTracking().FirstOrDefaultAsync(r => r.Id == segmentId && r.Status == CustomerSegmentRuleStatus.Active,
            cancellationToken);
        if (rule is null) return [];
        var members = (await segments.MembersAsync(rule.Parsed, cancellationToken)).Select(m => m.ContactId).ToHashSet();
        return contactIds.Where(members.Contains).ToList();
    }

    private async Task ScheduleAsync(CareProgram program, IEnumerable<Guid> contactIds, string key, DateOnly dueOn, CancellationToken cancellationToken)
    {
        var ids = contactIds.Distinct().ToList();
        if (ids.Count == 0) return;
        var existing = (await db.CareProgramRuns.AsNoTracking().Where(r => r.CareProgramId == program.Id && r.Key == key && ids.Contains(r.ContactId))
            .Select(r => r.ContactId).ToListAsync(cancellationToken)).ToHashSet();
        foreach (var id in ids.Where(i => !existing.Contains(i)))
            db.CareProgramRuns.Add(CareProgramRun.Create(currentUser.CompanyId, program.Id, id, key, dueOn));
    }

    private async Task<int> ExecuteDueAsync(DateOnly today, IReadOnlyDictionary<Guid, CareProgram> programs, CancellationToken cancellationToken)
    {
        var activeIds = programs.Keys.ToList();
        var due = await db.CareProgramRuns.Where(r => r.Outcome == CareProgramRunOutcome.Scheduled && r.DueOn <= today && activeIds.Contains(r.CareProgramId))
            .Take(500).ToListAsync(cancellationToken);
        if (due.Count == 0) return 0;
        var contactIds = due.Select(r => r.ContactId).Distinct().ToList();
        var contacts = await db.Contacts.AsNoTracking().Where(c => contactIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, cancellationToken);
        var partnerIds = contacts.Values.Select(c => c.PartnerId).Distinct().ToList();
        var customers = (await db.Customers.AsNoTracking().Where(c => partnerIds.Contains(c.PartnerId) && c.Status == CustomerStatus.Active).ToListAsync(cancellationToken))
            .ToDictionary(c => c.PartnerId);
        var names = await partners.GetPartnerProfilesAsync(partnerIds, cancellationToken);
        var consents = await messaging.ConsentsAsync(contactIds, cancellationToken);
        foreach (var run in due)
        {
            var program = programs[run.CareProgramId];
            if (!contacts.TryGetValue(run.ContactId, out var contact) || !contact.IsActive || !customers.TryGetValue(contact.PartnerId, out var customer))
            {
                run.Complete(CareProgramRunOutcome.Failed, LocalizedText.Encode("Người liên hệ hoặc khách hàng không còn hoạt động."));
                continue;
            }
            var customerName = names.GetValueOrDefault(contact.PartnerId)?.Name ?? "";
            var body = CareMessaging.Fill(program.MessageTemplate, contact.Name, customerName);
            try
            {
                if (program.Channel == CareProgramChannel.Care_Task)
                {
                    var task = CustomerCareTask.Create(currentUser.CompanyId, customer.Id, null,
                        CareMessaging.Fill(program.Subject ?? program.Name, contact.Name, customerName), customer.OwnerUserId,
                        EmsTime.StartOfLocalDayUtc(today).AddHours(17));
                    db.CustomerCareTasks.Add(task);
                    run.Complete(CareProgramRunOutcome.Task_Created, LocalizedText.Encode("Đã tạo việc chăm sóc \"{0}\".", task.Title));
                    continue;
                }
                // Khảo sát hài lòng: mỗi người nhận một đường dẫn riêng; chỉ lưu lời mời khi tin đã xếp hàng gửi.
                SurveyInvitation? invitation = null;
                if (body.Contains(SurveyLinks.Placeholder, StringComparison.Ordinal))
                {
                    if (!surveys.Configured)
                    {
                        run.Complete(CareProgramRunOutcome.Failed, LocalizedText.Encode("Chưa cấu hình địa chỉ trang khảo sát (Cấu hình hệ thống → Khảo sát hài lòng) cho biến {0}.", "{{Survey_Link}}"));
                        continue;
                    }
                    (invitation, var url) = surveys.Create(currentUser.CompanyId, customer.Id, contact.Id, run.Id);
                    body = body.Replace(SurveyLinks.Placeholder, url, StringComparison.Ordinal);
                }
                // Zalo mẫu (ZBS) dùng đồng ý kênh Zalo (2026-11-23).
                var channel = program.Channel == CareProgramChannel.Zalo_Template ? ContactConsentChannel.Zalo : Enum.Parse<ContactConsentChannel>(program.Channel.ToString());
                var (outcome, messageId) = await messaging.SendAsync(contact, channel, CareMessaging.Fill(program.Subject ?? program.Name, contact.Name, customerName),
                    body, consents, CareProgramWorkflow.Type, program.Id, cancellationToken, customerName,
                    program.Channel == CareProgramChannel.Zalo_Template ? program.ZaloTemplateId : null);
                if (invitation is not null && outcome == "Queued") db.SurveyInvitations.Add(invitation);
                run.Complete(outcome switch
                {
                    "Queued" => CareProgramRunOutcome.Sent,
                    "No_Consent" => CareProgramRunOutcome.No_Consent,
                    "No_Address" => CareProgramRunOutcome.No_Address,
                    "Channel_Disabled" => CareProgramRunOutcome.Channel_Disabled,
                    _ => CareProgramRunOutcome.Failed,
                }, RunDetail(outcome, messageId is not null));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Chương trình chăm sóc {Program} lỗi với người liên hệ {Contact}.", program.Code, contact.Id);
                // Không đưa thông báo lỗi kỹ thuật ra màn hình (đã ghi nhật ký máy chủ ở trên).
                run.Complete(CareProgramRunOutcome.Failed, LocalizedText.Encode("Lỗi hệ thống khi xử lý người liên hệ này – xem nhật ký máy chủ."));
            }
        }
        await db.SaveChangesAsync(cancellationToken);
        return due.Count;
    }

    /// <summary>
    /// Chi tiết lượt chạy cho người đọc (rà soát hiển thị 2026-12-10): không ghi mã tin/GUID hay mã lỗi kỹ thuật; câu lưu dạng đa ngôn ngữ (LocalizedText),
    /// dịch theo người xem khi đọc. Trạng thái (Đã gửi, Không có đồng ý…) đã hiện ở cột kết quả.
    /// </summary>
    internal static string? RunDetail(string outcome, bool queued) => outcome switch
    {
        "Queued" when queued => LocalizedText.Encode("Đã xếp hàng gửi – theo dõi ở Email → Theo dõi tin SMS / Zalo."),
        "Queued" or "No_Consent" or "No_Address" or "Channel_Disabled" => null,
        _ => LocalizedText.Encode("Không gửi được ({0}) – xem Email → Theo dõi tin SMS / Zalo.", outcome),
    };
}
