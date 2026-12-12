using System.Text;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Communication.Application.Campaigns;
using Ems.Modules.Communication.Application;
using Ems.Modules.Documents.Application;
using Ems.Modules.Documents.Application.Documents;
using Ems.Modules.Documents.Contracts;
using Ems.Modules.Documents.Domain;
using Ems.Modules.Documents.Infrastructure;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.Organization.Application.Departments;
using Ems.Modules.Organization.Application.Positions;
using Ems.Modules.Security.Application.Users;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.UnitTests.Documents;

/// <summary>
/// Rà soát luồng 2026-12-11 (SQ11, AC08, AC12): B4 thông báo giao xử lý / yêu cầu đọc qua Outbox cùng giao dịch; B5 yêu cầu đọc nhắm bản đang hiệu lực;
/// LN-C15 phát hành báo phạm vi phân phối, văn bản thay thế tự chuyển bản cũ sang Bị thay thế; LN-C17 truy cập ngoài phạm vi ghi "Access_Denied", vẫn 404.
/// </summary>
public sealed class DocumentFlowReviewTests : IDisposable
{
    private readonly TestApp _app = new();
    private Guid _kcc, _knoi, _decision, _nurse1, _nurse2, _user1, _user2;
    private DateOnly Today => DateOnly.FromDateTime(_app.Clock.Now.UtcDateTime);

    private static byte[] Pdf(string text) => Encoding.UTF8.GetBytes("%PDF-1.7\n" + text);

    private async Task SeedAsync()
    {
        _kcc = (await _app.Send(new CreateDepartmentCommand("KCC", "Khoa Cấp cứu", null, null, new DateOnly(2020, 1, 1), null, null))).Value.Id;
        await _app.ApproveAsync("Department", _kcc);
        _knoi = (await _app.Send(new CreateDepartmentCommand("KNOI", "Khoa Nội", null, null, new DateOnly(2020, 1, 1), null, null))).Value.Id;
        await _app.ApproveAsync("Department", _knoi);
        (_nurse1, _user1) = await StaffAsync("DD01", _kcc);
        (_nurse2, _user2) = await StaffAsync("DD02", _knoi);
        _decision = (await _app.Send(new SaveDocumentTypeCommand(null, null, "QD", "Quyết định", "QĐ", 10))).Value.Id;
    }

    private async Task<(Guid Employee, Guid User)> StaffAsync(string code, Guid department)
    {
        var position = (await _app.Send(new CreatePositionCommand(department, $"P{code}", "Điều dưỡng", 5, null))).Value.Id;
        var employee = (await _app.Send(new CreateEmployeeCommand(code, $"Điều dưỡng {code}", null, null, null, null, null))).Value.Id;
        await _app.Send(new CreateAssignmentCommand(employee, position, department, true, new DateOnly(2025, 1, 1), null));
        await _app.ApproveAsync("Employee", employee);
        var user = (await _app.Send(new CreateUserCommand(code.ToLowerInvariant(), "Employee", employee, null))).Value.Id;
        return (employee, user);
    }

    private SaveDocumentDetailRequest Detail(Guid department, string number, Guid? replaces = null) =>
        new(department, _decision, "Internal", number, new DateOnly(2026, 11, 1), null, "Normal", null, null, replaces);

    private Task<Result<RegistryEntryDto>> Create(string name, SaveDocumentDetailRequest detail) =>
        _app.Send(new CreateRegisteredDocumentCommand(null, name, "Thường", detail, "vb.pdf", new MemoryStream(Pdf(name)), null, null));

    private async Task ReviewAsync(Guid documentId) => await _app.WithScope(async sp =>
    {
        var handler = sp.GetServices<IWorkflowOutcomeHandler>().Single(h => h.ResourceType == "Document");
        var current = DocumentWorkflowResource.VersionOf(await sp.GetRequiredService<IDocumentsDbContext>().Documents.SingleAsync(d => d.Id == documentId));
        await handler.ApplyAsync(new WorkflowCompletion(Guid.NewGuid(), "Document", documentId, current, WorkflowOutcome.Approved));
        return 0;
    });

    private async Task<Result<DocumentDto>> PublishAsync(Guid documentId)
    {
        await ReviewAsync(documentId);
        var reviewed = (await _app.Send(new GetDocumentQuery(documentId))).Value;
        return await _app.Send(new PublishDocumentCommand(documentId, Convert.FromBase64String(reviewed.RowVersion)));
    }

    private Task<List<Ems.Modules.Communication.Domain.Notification>> NotificationsAsync(string keyPrefix) =>
        _app.Eml(db => db.Notifications.Where(n => n.DeduplicationKey.StartsWith(keyPrefix)).ToListAsync());

    private async Task<DocumentStatus> StatusAsync(Guid id) => await _app.Doc(db => db.Documents.Where(d => d.Id == id).Select(d => d.Status).SingleAsync());

    // ---- B4: thông báo qua Outbox cùng giao dịch ----

    [Fact]
    public async Task B4_assignment_notification_is_written_to_outbox_in_the_same_save_and_created_by_the_worker_once()
    {
        await SeedAsync();
        var doc = (await Create("Kế hoạch trực Tết", Detail(_kcc, "01/QĐ"))).Value;

        var assigned = await _app.Send(new AssignDocumentCommand(doc.Document.Id, new CreateDocumentAssignmentRequest(null, _knoi, "Triển khai", null)));
        Assert.True(assigned.IsSuccess);

        Assert.Empty(await NotificationsAsync("DOC_ASSIGN:")); // chưa tạo ngoài giao dịch
        Assert.Equal(1, await _app.Sys(db => db.OutboxEvents.CountAsync(e => e.SourceId == assigned.Value.Assignment.Id
                                                                           && e.Payload.Contains("\"DocumentAssigned\""))));
        Assert.Equal(1, await _app.RunOutboxAsync<DocumentAssignedHandler>());
        Assert.Equal([_user2], (await NotificationsAsync("DOC_ASSIGN:")).Select(n => n.UserId));

        // Worker nhận lại việc (vd lease hết) → không báo hai lần.
        Assert.Equal(0, await _app.WithScope(sp => sp.GetRequiredService<DocumentNotifier>().AssignedAsync(assigned.Value.Assignment.Id, CancellationToken.None)));
        Assert.Single(await NotificationsAsync("DOC_ASSIGN:"));
    }

    [Fact]
    public async Task B4_failed_assignment_writes_no_outbox_event_and_no_notification()
    {
        await SeedAsync();
        var doc = (await Create("Kế hoạch", Detail(_kcc, "02/QĐ"))).Value;

        var invalid = await _app.Send(new AssignDocumentCommand(doc.Document.Id, new CreateDocumentAssignmentRequest(_nurse1, _kcc, "x", null)));

        Assert.True(invalid.IsFailure);
        Assert.False(await _app.Sys(db => db.OutboxEvents.AnyAsync(e => e.Payload.Contains("\"DocumentAssigned\""))));
        Assert.Equal(0, await _app.RunOutboxAsync<DocumentAssignedHandler>());
    }

    [Fact]
    public async Task B4_read_requirement_notification_goes_through_outbox()
    {
        await SeedAsync();
        var doc = (await Create("Quy trình rửa tay", Detail(_kcc, "03/QĐ"))).Value;
        Assert.True((await PublishAsync(doc.Document.Id)).IsSuccess);

        Assert.True((await _app.Send(new RequireReadCommand(doc.Document.Id, new RequireReadRequest([_nurse2], null, null)))).IsSuccess);

        Assert.Empty(await NotificationsAsync("DOC_READ:"));
        Assert.Equal(1, await _app.RunOutboxAsync<DocumentReadRequestedHandler>());
        Assert.Equal([_user2], (await NotificationsAsync("DOC_READ:")).Select(n => n.UserId));
    }

    // ---- B5: yêu cầu đọc nhắm bản đang hiệu lực ----

    [Fact]
    public async Task B5_read_requirement_targets_the_version_in_effect_not_the_highest_number()
    {
        await SeedAsync();
        var doc = (await Create("Quy chế chi tiêu", Detail(_kcc, "04/QĐ"))).Value;
        var future = await _app.Send(new UploadDocumentVersionCommand(doc.Document.Id, "quy-che-2027.pdf", new MemoryStream(Pdf("ban 2027")),
            Today.AddDays(30), null));
        Assert.True(future.IsSuccess, future.IsFailure ? future.Error.Code : null);
        Assert.True((await PublishAsync(doc.Document.Id)).IsSuccess);

        var required = Assert.Single((await _app.Send(new RequireReadCommand(doc.Document.Id, new RequireReadRequest([_nurse2], null, null)))).Value);

        Assert.Equal(doc.LatestVersionId, required.Requirement.DocumentVersionId); // bản 1 (đang hiệu lực), không phải bản 2 (hiệu lực sau 30 ngày)
        Assert.NotEqual(future.Value.Id, required.Requirement.DocumentVersionId);
    }

    [Fact]
    public async Task B5_no_version_in_effect_today_blocks_the_read_requirement()
    {
        await SeedAsync();
        var created = await _app.Send(new CreateRegisteredDocumentCommand(null, "Quy định mới", "Thường", Detail(_kcc, "05/QĐ"), "vb.pdf",
            new MemoryStream(Pdf("moi")), Today.AddDays(10), null));
        Assert.True((await PublishAsync(created.Value.Document.Id)).IsSuccess);

        var result = await _app.Send(new RequireReadCommand(created.Value.Document.Id, new RequireReadRequest([_nurse2], null, null)));

        Assert.Equal("DOC_NO_EFFECTIVE_VERSION", result.Error.Code);
    }

    // ---- LN-C15: phát hành báo phạm vi phân phối; văn bản thay thế ----

    [Fact]
    public async Task C15_publishing_notifies_the_managing_department_and_people_assigned_to_the_document()
    {
        await SeedAsync();
        var doc = (await Create("Quy định trang phục", Detail(_kcc, "06/QĐ"))).Value;
        await _app.Send(new AssignDocumentCommand(doc.Document.Id, new CreateDocumentAssignmentRequest(_nurse2, null, "Phổ biến", null)));

        Assert.True((await PublishAsync(doc.Document.Id)).IsSuccess);
        Assert.Equal(1, await _app.RunOutboxAsync<DocumentPublishedHandler>());

        var users = (await NotificationsAsync("DOC_PUBLISHED:")).Select(n => n.UserId).Order().ToList();
        Assert.Equal(new[] { _user1, _user2 }.Order(), users); // KCC (đơn vị quản lý) + người được giao
        Assert.Equal(0, await _app.RunOutboxAsync<DocumentPublishedHandler>());
    }

    [Fact]
    public async Task C15_publishing_a_replacing_document_supersedes_the_old_one_in_the_same_save_and_notifies_old_readers()
    {
        await SeedAsync();
        var old = (await Create("Quy trình cũ", Detail(_kcc, "07/QĐ"))).Value;
        Assert.True((await PublishAsync(old.Document.Id)).IsSuccess);
        await _app.Send(new RequireReadCommand(old.Document.Id, new RequireReadRequest([_nurse2], null, null)));

        var replacing = await Create("Quy trình mới", Detail(_kcc, "08/QĐ", old.Document.Id));
        Assert.True(replacing.IsSuccess, replacing.IsFailure ? replacing.Error.Code : null);
        Assert.Equal(old.Document.Id, replacing.Value.Detail!.ReplacesDocumentId);
        Assert.Equal(DocumentStatus.Published, await StatusAsync(old.Document.Id)); // chưa phát hành bản mới → bản cũ còn hiệu lực

        Assert.True((await PublishAsync(replacing.Value.Document.Id)).IsSuccess);

        Assert.Equal(DocumentStatus.Superseded, await StatusAsync(old.Document.Id));
        Assert.Equal(DocumentStatus.Published, await StatusAsync(replacing.Value.Document.Id)); // không có hai bản cùng Đã phát hành
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(a => a.Action == "Auto_Supersede" && a.ResourceId == old.Document.Id)));
        await _app.RunOutboxAsync<DocumentPublishedHandler>();
        var notified = (await NotificationsAsync($"DOC_PUBLISHED:{replacing.Value.Document.Id:N}")).Select(n => n.UserId).ToList();
        Assert.Contains(_user2, notified); // người đang phải đọc bản cũ biết đã có bản thay thế
        Assert.Contains(_user1, notified);
    }

    [Fact]
    public async Task C15_replacement_link_is_validated()
    {
        await SeedAsync();
        var draft = (await Create("Bản nháp", Detail(_kcc, "09/QĐ"))).Value;
        Assert.Equal("DOC_REPLACED_NOT_PUBLISHED", (await Create("Thay bản nháp", Detail(_kcc, "10/QĐ", draft.Document.Id))).Error.Code);
        Assert.Equal("DOCUMENT_REFERENCE_NOT_FOUND", (await Create("Thay bản không có", Detail(_kcc, "11/QĐ", Guid.NewGuid()))).Error.Code);

        var published = (await Create("Bản đang dùng", Detail(_kcc, "12/QĐ"))).Value;
        Assert.True((await PublishAsync(published.Document.Id)).IsSuccess);
        Assert.True((await Create("Thay lần 1", Detail(_kcc, "13/QĐ", published.Document.Id))).IsSuccess);
        Assert.Equal("DOC_REPLACED_ALREADY_LINKED", (await Create("Thay lần 2", Detail(_kcc, "14/QĐ", published.Document.Id))).Error.Code);

        var self = await _app.Send(new SaveDocumentDetailCommand(draft.Document.Id, Detail(_kcc, "09/QĐ", draft.Document.Id)));
        Assert.Equal(ErrorType.Validation, self.Error.Type);
    }

    [Fact]
    public async Task C15_publish_is_blocked_when_the_replaced_document_is_no_longer_published()
    {
        await SeedAsync();
        var old = (await Create("Bản cũ", Detail(_kcc, "15/QĐ"))).Value;
        Assert.True((await PublishAsync(old.Document.Id)).IsSuccess);
        var replacing = (await Create("Bản mới", Detail(_kcc, "16/QĐ", old.Document.Id))).Value;
        var current = (await _app.Send(new GetDocumentQuery(old.Document.Id))).Value;
        Assert.True((await _app.Send(new ArchiveDocumentCommand(old.Document.Id, Convert.FromBase64String(current.RowVersion)))).IsSuccess);

        var result = await PublishAsync(replacing.Document.Id);

        Assert.Equal("DOC_REPLACED_NOT_PUBLISHED", result.Error.Code);
        Assert.Equal(DocumentStatus.Reviewed, await StatusAsync(replacing.Document.Id));
        Assert.Equal(DocumentStatus.Archived, await StatusAsync(old.Document.Id));
    }

    // ---- LN-C17: ngoài phạm vi → 404 + "Access_Denied" ----

    [Fact]
    public async Task C17_document_outside_scope_returns_404_and_is_logged_once_while_missing_id_is_not_logged()
    {
        await SeedAsync();
        var doc = (await Create("Văn bản mật", Detail(_kcc, "17/QĐ"))).Value;
        _app.Permissions.Scopes[DocumentPermissions.Read] = [new PermissionScope(ScopeTypes.Self, null)];
        _app.User.UserId = _user2; // không tạo văn bản, không được giao

        var outside = await _app.Send(new GetDocumentQuery(doc.Document.Id));
        var missing = await _app.Send(new GetDocumentQuery(Guid.NewGuid()));

        Assert.Equal(ErrorType.NotFound, outside.Error.Type);
        Assert.Equal(ErrorType.NotFound, missing.Error.Type);
        var logged = Assert.Single(_app.Denied.OutOfScope);
        Assert.Equal(("Document", doc.Document.Id, DocumentPermissions.Read), logged);

        // Nhiều lần kiểm phạm vi trong một yêu cầu (vd giao xử lý) chỉ ghi một dòng.
        _app.Permissions.Scopes[DocumentPermissions.AssignmentManage] = [new PermissionScope(ScopeTypes.Company, null)];
        await _app.Send(new Ems.Modules.Documents.Application.Documents.ListAssignmentsQuery(doc.Document.Id));
        Assert.Equal(2, _app.Denied.OutOfScope.Count);
    }

    [Fact]
    public async Task C17_email_campaign_outside_scope_returns_404_and_is_logged()
    {
        var campaign = (await _app.Send(new CreateEmailCampaignCommand(null, "Tiêu đề", "<p>Nội dung</p>"))).Value;
        _app.Permissions.Scopes[CommunicationPermissions.CampaignRead] = [new PermissionScope(ScopeTypes.Self, null)];
        _app.User.UserId = Guid.NewGuid();

        var result = await _app.Send(new GetEmailCampaignQuery(campaign.Id));

        Assert.Equal(ErrorType.NotFound, result.Error.Type);
        Assert.Equal(("Email_Campaign", campaign.Id), (Assert.Single(_app.Denied.OutOfScope).Resource, _app.Denied.OutOfScope[0].ResourceId));
    }

    public void Dispose() => _app.Dispose();
}
