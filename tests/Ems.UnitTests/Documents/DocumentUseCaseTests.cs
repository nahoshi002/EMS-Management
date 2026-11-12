using System.Security.Cryptography;
using System.Text;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Documents.Application;
using Ems.Modules.Documents.Application.Documents;
using Ems.Modules.Documents.Contracts;
using Ems.Modules.Documents.Domain;
using Ems.Modules.HumanResource.Application;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.UnitTests.Documents;

/// <summary>DOC qua pipeline thật (quyền, validation, handler) + kho tệp cục bộ thật. Tên test mang mã FR/BR/sơ đồ.</summary>
public sealed class DocumentUseCaseTests : IDisposable
{
    private readonly TestApp _app = new();

    private static byte[] Pdf(string text) => Encoding.UTF8.GetBytes("%PDF-1.7\n" + text);

    private static byte[] Rv(IVersionedDtoLike dto) => Convert.FromBase64String(dto.RowVersion);

    private async Task<DocumentDto> Draft(string code = "QT-01") =>
        (await _app.Send(new CreateDocumentCommand(code, $"Quy trình {code}", "Quy_Trinh", "Noi_Bo"))).Value;

    private Task<Result<DocumentVersionDto>> Upload(Guid documentId, byte[] bytes, string fileName = "quy-trinh.pdf",
        DateOnly? from = null, DateOnly? to = null) =>
        _app.Send(new UploadDocumentVersionCommand(documentId, fileName, new MemoryStream(bytes), from, to));

    private async Task<DocumentDto> Get(Guid id) => (await _app.Send(new GetDocumentQuery(id))).Value;

    /// <summary>Soạn → tải tệp → duyệt → phát hành (không ký).</summary>
    private async Task<(DocumentDto Document, DocumentVersionDto Version)> Published(string code = "QT-01", byte[]? bytes = null)
    {
        var draft = await Draft(code);
        var version = (await Upload(draft.Id, bytes ?? Pdf(code))).Value;
        var reviewed = await Approve(draft.Id);
        var published = (await _app.Send(new PublishDocumentCommand(draft.Id, Rv(new(reviewed.RowVersion))))).Value;
        return (published, version);
    }

    private async Task<IVersionedDtoLike> GetLike(Guid id) => new((await Get(id)).RowVersion);

    /// <summary>Kết quả quy trình như Worker giao (SYS → DOC qua IWorkflowOutcomeHandler). version null = phiên bản hiện tại.</summary>
    private Task ApplyOutcome(Guid documentId, string? version, WorkflowOutcome outcome) =>
        _app.WithScope(async sp =>
        {
            var current = DocumentWorkflowResource.VersionOf(
                await sp.GetRequiredService<Ems.Modules.Documents.Infrastructure.Persistence.DocumentsDbContext>().Documents.SingleAsync(d => d.Id == documentId));
            var handler = sp.GetServices<IWorkflowOutcomeHandler>().Single(h => h.ResourceType == "Document");
            await handler.ApplyAsync(new WorkflowCompletion(Guid.NewGuid(), "Document", documentId, version ?? current, outcome));
            return 0;
        });

    /// <summary>AC08 "Được duyệt": quy trình Approved đúng phiên bản hiện tại → Reviewed.</summary>
    private async Task<DocumentDto> Approve(Guid documentId)
    {
        await ApplyOutcome(documentId, null, WorkflowOutcome.Approved);
        return await Get(documentId);
    }

    private async Task<byte[]> Download(Guid versionId)
    {
        var result = await _app.Send(new DownloadDocumentVersionQuery(versionId));
        Assert.True(result.IsSuccess, result.Error.Code);
        await using var content = result.Value.Content;
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer);
        return buffer.ToArray();
    }

    // ---- FR-DOC-001, FR-DOC-002, AC08: vòng đời ----

    [Fact]
    public async Task FR_DOC_001_document_code_is_unique_in_company()
    {
        await Draft("CV-001");
        var duplicate = await _app.Send(new CreateDocumentCommand("CV-001", "Khác", "Cong_Van", "Noi_Bo"));
        Assert.Equal("DOCUMENT_DUPLICATE_CODE", duplicate.Error.Code);
    }

    [Fact]
    public async Task AC08_draft_review_sign_publish_with_separate_statuses()
    {
        var draft = await Draft();
        Assert.Equal("Draft", draft.Status);
        await Upload(draft.Id, Pdf("v1"));

        var reviewed = await Approve(draft.Id);
        var signed = await _app.Send(new SignDocumentCommand(draft.Id, Rv(new(reviewed.RowVersion))));
        var published = await _app.Send(new PublishDocumentCommand(draft.Id, Rv(new(signed.Value.RowVersion))));

        Assert.Equal(new[] { "Reviewed", "Signed", "Published" }, new[] { reviewed.Status, signed.Value.Status, published.Value.Status });

        // SQ00: phát hành sinh Outbox_Event trong cùng lần lưu.
        var events = await _app.Doc(db => db.OutboxEvents.Where(e => e.SourceId == draft.Id).CountAsync());
        Assert.Equal(1, events);
    }

    [Fact]
    public async Task AC08_publish_without_signature_when_not_required()
    {
        var (document, _) = await Published();
        Assert.Equal("Published", document.Status);
    }

    [Fact]
    public async Task AC08_submit_requires_a_file_version()
    {
        var draft = await Draft();
        var result = await _app.Send(new SubmitDocumentCommand(draft.Id));
        Assert.Equal("DOC_DOCUMENT_HAS_NO_VERSION", result.Error.Code);
    }

    [Fact]
    public async Task BR_WF_01_approval_of_an_outdated_version_does_not_review_document()
    {
        var draft = await Draft();
        await Upload(draft.Id, Pdf("v1"));
        var staleVersion = await _app.Doc(async db => DocumentWorkflowResource.VersionOf(await db.Documents.SingleAsync()));

        _app.Clock.Now = _app.Clock.Now.AddMinutes(5);
        await _app.Send(new UpdateDocumentCommand(draft.Id, Rv(await GetLike(draft.Id)), "QT-01", "Tên sửa sau khi trình", "Quy_Trinh", "Noi_Bo"));
        await ApplyOutcome(draft.Id, staleVersion, WorkflowOutcome.Approved);

        Assert.Equal("Draft", (await Get(draft.Id)).Status);
    }

    [Theory]
    [InlineData(WorkflowOutcome.Rejected)]
    [InlineData(WorkflowOutcome.Returned)]
    [InlineData(WorkflowOutcome.Cancelled)]
    public async Task AC08_rejected_or_returned_document_stays_draft(WorkflowOutcome outcome)
    {
        var draft = await Draft();
        await Upload(draft.Id, Pdf("v1"));
        await ApplyOutcome(draft.Id, null, outcome);
        Assert.Equal("Draft", (await Get(draft.Id)).Status);
    }

    [Fact]
    public async Task AC08_blocked_transitions_return_409()
    {
        var draft = await Draft();
        await Upload(draft.Id, Pdf("v1"));

        var publishDraft = await _app.Send(new PublishDocumentCommand(draft.Id, Rv(await GetLike(draft.Id))));
        Assert.Equal("DOC_DOCUMENT_INVALID_STATUS_TRANSITION", publishDraft.Error.Code);
        Assert.Equal(ErrorType.Conflict, publishDraft.Error.Type);

        var (published, _) = await Published("QT-02");
        var signPublished = await _app.Send(new SignDocumentCommand(published.Id, Rv(new(published.RowVersion))));
        Assert.Equal("DOC_DOCUMENT_INVALID_STATUS_TRANSITION", signPublished.Error.Code);
    }

    [Fact]
    public async Task AC08_supersede_then_archive_keeps_old_version_downloadable()
    {
        var (published, version) = await Published(bytes: Pdf("bản gốc"));
        var superseded = await _app.Send(new SupersedeDocumentCommand(published.Id, Rv(new(published.RowVersion))));
        var archived = await _app.Send(new ArchiveDocumentCommand(published.Id, Rv(new(superseded.Value.RowVersion))));

        Assert.Equal("Archived", archived.Value.Status);
        Assert.Equal(Pdf("bản gốc"), await Download(version.Id)); // "Bản cũ vẫn truy xuất được"
    }

    [Fact]
    public async Task FR_DOC_002_BR_DOC_01_reviewed_document_keeps_content_files_and_links()
    {
        var draft = await Draft();
        await Upload(draft.Id, Pdf("v1"));
        var reviewed = await Approve(draft.Id);

        var update = await _app.Send(new UpdateDocumentCommand(draft.Id, Rv(new(reviewed.RowVersion)), "QT-01", "Tên mới", "Quy_Trinh", "Noi_Bo"));
        var upload = await Upload(draft.Id, Pdf("v2"));
        var employee = await _app.Send(new CreateEmployeeCommand("NV01", "A", null, null, null, null, null));
        var link = await _app.Send(new CreateDocumentLinkCommand(draft.Id, "Employee", employee.Value.Id, "Theo_Nguon"));

        Assert.All(new[] { update.Error, upload.Error, link.Error }, e => Assert.Equal("DOC_DOCUMENT_NOT_EDITABLE", e.Code));
        Assert.Equal(1, await _app.Doc(db => db.DocumentVersions.CountAsync()));
    }

    [Fact]
    public async Task BR_DATA_02_stale_row_version_is_rejected()
    {
        var draft = await Draft();
        var result = await _app.Send(new UpdateDocumentCommand(draft.Id, [1, 2, 3], "QT-01", "X", "Quy_Trinh", "Noi_Bo"));
        Assert.Equal("VERSION_MISMATCH", result.Error.Code);
    }

    // ---- FR-DOC-005, FR-DOC-004: phiên bản tệp ----

    [Fact]
    public async Task FR_DOC_005_replacing_file_creates_new_version_and_keeps_previous()
    {
        var draft = await Draft();
        var v1 = (await Upload(draft.Id, Pdf("nội dung 1"))).Value;
        var v2 = (await Upload(draft.Id, Pdf("nội dung 2"), "quy-trinh-sua.pdf")).Value;

        Assert.Equal(new[] { 1, 2 }, new[] { v1.VersionNumber, v2.VersionNumber });
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(Pdf("nội dung 1"))), v1.Checksum);
        Assert.Equal("application/pdf", v1.MimeType);
        Assert.Equal(Pdf("nội dung 1"), await Download(v1.Id));
        Assert.Equal(Pdf("nội dung 2"), await Download(v2.Id));

        var versions = await _app.Send(new ListDocumentVersionsQuery(draft.Id));
        Assert.Equal(new[] { 2, 1 }, versions.Value.Select(v => v.VersionNumber));
    }

    [Theory]
    [InlineData("bao-cao.exe", "MZ binary")]           // phần mở rộng không được phép
    [InlineData("bao-cao.pdf", "\u0089PNG giả")]        // đuôi .pdf nhưng nội dung không phải PDF
    [InlineData("anh.png", "%PDF-1.7 thật ra là pdf")] // đuôi .png nhưng chữ ký PDF
    public async Task Upload_rejects_disallowed_or_mismatched_file_type(string fileName, string content)
    {
        var draft = await Draft();
        var result = await Upload(draft.Id, Encoding.Latin1.GetBytes(content), fileName);
        Assert.Equal("DOC_FILE_TYPE_NOT_ALLOWED", result.Error.Code);
    }

    [Fact]
    public async Task Upload_rejects_empty_and_oversized_files()
    {
        var draft = await Draft();
        Assert.Equal("DOC_FILE_EMPTY", (await Upload(draft.Id, [])).Error.Code);

        var big = new byte[TestApp.MaxFileSizeBytes + 1];
        "%PDF-"u8.CopyTo(big);
        Assert.Equal("DOC_FILE_TOO_LARGE", (await Upload(draft.Id, big)).Error.Code);
    }

    [Fact]
    public async Task Upload_rejects_effective_range_that_is_not_half_open()
    {
        var draft = await Draft();
        var day = new DateOnly(2027, 1, 1);
        var result = await Upload(draft.Id, Pdf("x"), from: day, to: day);
        Assert.Equal(ErrorType.Validation, result.Error.Type);
    }

    [Fact]
    public async Task FR_DOC_004_one_current_version_at_a_time()
    {
        var draft = await Draft();
        var v1 = (await Upload(draft.Id, Pdf("2026"), from: new DateOnly(2026, 1, 1))).Value;
        var v2 = (await Upload(draft.Id, Pdf("2027"), from: new DateOnly(2027, 1, 1))).Value;

        // Bản nháp chưa có bản hiện hành.
        Assert.Equal(ErrorType.NotFound, (await _app.Send(new GetCurrentDocumentVersionQuery(draft.Id, null))).Error.Type);

        var reviewed = await Approve(draft.Id);
        await _app.Send(new PublishDocumentCommand(draft.Id, Rv(new(reviewed.RowVersion))));

        var mid2026 = await _app.Send(new GetCurrentDocumentVersionQuery(draft.Id, new DateOnly(2026, 6, 1)));
        var day2027 = await _app.Send(new GetCurrentDocumentVersionQuery(draft.Id, new DateOnly(2027, 1, 1)));
        var before = await _app.Send(new GetCurrentDocumentVersionQuery(draft.Id, new DateOnly(2025, 12, 31)));

        Assert.Equal(v1.Id, mid2026.Value.Id);
        Assert.Equal(v2.Id, day2027.Value.Id); // [From, To): ngày bắt đầu của v2 đã thuộc v2
        Assert.Equal(ErrorType.NotFound, before.Error.Type);
    }

    // ---- FR-DOC-006, BR-DOC-01, SQ11: tải tệp đúng quyền ----

    [Fact]
    public async Task SQ11_download_writes_audit_log_before_returning_file()
    {
        var (_, version) = await Published();
        await Download(version.Id);

        var audits = await _app.Doc(db => db.AuditLogs.Where(a => a.Action == "Download" && a.ResourceId == version.Id).CountAsync());
        Assert.Equal(1, audits);
    }

    [Fact]
    public async Task FR_DOC_006_knowing_file_id_is_not_enough_outside_document_scope()
    {
        var (_, version) = await Published();
        _app.Permissions.Scopes[DocumentPermissions.Download] = [new PermissionScope(ScopeTypes.AssignedRecord, Guid.NewGuid())];

        var result = await _app.Send(new DownloadDocumentVersionQuery(version.Id));
        Assert.Equal(ErrorType.NotFound, result.Error.Type);
    }

    [Fact]
    public async Task FR_DOC_006_download_requires_permission_on_linked_source_record()
    {
        var employee = (await _app.Send(new CreateEmployeeCommand("NV01", "Nguyễn Văn An", null, null, null, null, null))).Value;
        var draft = await Draft("HD-NV01");
        var version = (await Upload(draft.Id, Pdf("hợp đồng"))).Value;
        Assert.True((await _app.Send(new CreateDocumentLinkCommand(draft.Id, "Employee", employee.Id, "Theo_Nguon"))).IsSuccess);

        Assert.Equal(Pdf("hợp đồng"), await Download(version.Id)); // có quyền xem hồ sơ nhân viên

        _app.Permissions.Denied.Add(HumanResourcePermissions.Employee.Read);
        var denied = await _app.Send(new DownloadDocumentVersionQuery(version.Id));

        Assert.Equal("DOC_SOURCE_ACCESS_DENIED", denied.Error.Code);
        Assert.Equal(ErrorType.Forbidden, denied.Error.Type);
        Assert.Contains(_app.Denied.Records, r => r.Resource == "Document_Version"); // AC12: ghi nhật ký từ chối
    }

    [Fact]
    public async Task FR_DOC_006_source_scope_follows_owner_module_scope()
    {
        var employee = (await _app.Send(new CreateEmployeeCommand("NV01", "A", null, null, null, null, null))).Value;
        var draft = await Draft("HD-NV01");
        var version = (await Upload(draft.Id, Pdf("hợp đồng"))).Value;
        await _app.Send(new CreateDocumentLinkCommand(draft.Id, "Employee", employee.Id, "Theo_Nguon"));

        // Chỉ được xem hồ sơ nhân viên khác → không tải được tệp gắn với NV01.
        _app.Permissions.Scopes[HumanResourcePermissions.Employee.Read] = [new PermissionScope(ScopeTypes.AssignedRecord, Guid.NewGuid())];
        Assert.Equal("DOC_SOURCE_ACCESS_DENIED", (await _app.Send(new DownloadDocumentVersionQuery(version.Id))).Error.Code);
    }

    [Fact]
    public async Task BR_DOC_01_tampered_file_is_not_served()
    {
        var (_, version) = await Published();
        var key = await _app.Doc(db => db.DocumentVersions.Where(v => v.Id == version.Id).Select(v => v.StorageKey).SingleAsync());
        var path = Path.Combine(_app.FileRoot, key.Replace('/', Path.DirectorySeparatorChar));
        File.SetAttributes(path, FileAttributes.Normal);
        await File.WriteAllBytesAsync(path, Pdf("đã bị sửa"));

        var result = await _app.Send(new DownloadDocumentVersionQuery(version.Id));
        Assert.Equal("DOC_FILE_INTEGRITY_FAILED", result.Error.Code);
    }

    [Fact]
    public void Version_dto_does_not_expose_storage_key()
    {
        Assert.DoesNotContain(typeof(DocumentVersionDto).GetProperties(), p => p.Name == "StorageKey");
    }

    // ---- FR-DOC-005, quy tắc 11: liên kết hồ sơ nguồn ----

    [Fact]
    public async Task Rule_11_link_source_type_and_record_are_validated()
    {
        var draft = await Draft();
        var employee = (await _app.Send(new CreateEmployeeCommand("NV01", "A", null, null, null, null, null))).Value;

        // Loại nguồn không phân hệ nào đăng ký (tên giả định – không đổi khi thêm phân hệ).
        var unknownType = await _app.Send(new CreateDocumentLinkCommand(draft.Id, "Not_Registered_Type", Guid.NewGuid(), "Theo_Nguon"));
        var missing = await _app.Send(new CreateDocumentLinkCommand(draft.Id, "Employee", Guid.NewGuid(), "Theo_Nguon"));
        var ok = await _app.Send(new CreateDocumentLinkCommand(draft.Id, "Employee", employee.Id, "Theo_Nguon"));
        var duplicate = await _app.Send(new CreateDocumentLinkCommand(draft.Id, "Employee", employee.Id, "Theo_Nguon"));

        Assert.Equal("DOC_SOURCE_TYPE_NOT_SUPPORTED", unknownType.Error.Code);
        Assert.Equal("EMPLOYEE_REFERENCE_NOT_FOUND", missing.Error.Code);
        Assert.True(ok.IsSuccess);
        Assert.Equal("DOC_LINK_DUPLICATE", duplicate.Error.Code);
        Assert.Single((await _app.Send(new ListDocumentLinksQuery(draft.Id))).Value);
    }

    [Fact]
    public async Task Cannot_link_document_to_record_caller_cannot_see()
    {
        var draft = await Draft();
        var employee = (await _app.Send(new CreateEmployeeCommand("NV01", "A", null, null, null, null, null))).Value;
        _app.Permissions.Denied.Add(HumanResourcePermissions.Employee.Read);

        var result = await _app.Send(new CreateDocumentLinkCommand(draft.Id, "Employee", employee.Id, "Theo_Nguon"));
        Assert.Equal("DOC_SOURCE_ACCESS_DENIED", result.Error.Code);
    }

    // ---- FR-DOC-008: xác nhận đã đọc theo phiên bản ----

    [Fact]
    public async Task FR_DOC_008_read_confirmation_requires_published_document()
    {
        var draft = await Draft();
        var version = (await Upload(draft.Id, Pdf("v1"))).Value;
        var result = await _app.Send(new ConfirmDocumentReadCommand(version.Id));
        Assert.Equal("DOC_READ_REQUIRES_PUBLISHED", result.Error.Code);
    }

    [Fact]
    public async Task FR_DOC_008_read_is_tracked_per_version_and_not_duplicated()
    {
        var draft = await Draft();
        var v1 = (await Upload(draft.Id, Pdf("v1"))).Value;
        var v2 = (await Upload(draft.Id, Pdf("v2"))).Value;
        var reviewed = await Approve(draft.Id);
        await _app.Send(new PublishDocumentCommand(draft.Id, Rv(new(reviewed.RowVersion))));

        var first = await _app.Send(new ConfirmDocumentReadCommand(v1.Id));
        var again = await _app.Send(new ConfirmDocumentReadCommand(v1.Id));
        Assert.Equal(first.Value.Id, again.Value.Id);
        Assert.Equal(_app.User.UserId, first.Value.UserId);
        Assert.Equal(_app.Clock.Now, first.Value.ReadAt);

        // Đọc bản cũ không tính là đã đọc bản mới.
        Assert.Single((await _app.Send(new ListDocumentReadsQuery(v1.Id))).Value);
        Assert.Empty((await _app.Send(new ListDocumentReadsQuery(v2.Id))).Value);
    }

    // ---- FR-DOC-007, FR-IAM-004: tìm kiếm trong phạm vi ----

    [Fact]
    public async Task FR_DOC_007_search_does_not_reveal_documents_outside_scope()
    {
        var mine = await Draft("QT-CUA-TOI");
        _app.User.UserId = Guid.NewGuid();
        var others = await Draft("QT-KHAC");

        _app.Permissions.Scopes[DocumentPermissions.Read] = [new PermissionScope(ScopeTypes.Self, null)];
        var list = await _app.Send(new ListDocumentsQuery(new PageRequest(), "QT", null, null, null));

        Assert.Equal(others.Id, Assert.Single(list.Value.Items).Id); // người dùng hiện tại chỉ thấy văn bản mình tạo
        Assert.Equal(ErrorType.NotFound, (await _app.Send(new GetDocumentQuery(mine.Id))).Error.Type);
    }

    [Fact]
    public async Task BR_IAM_01_no_permission_means_denied()
    {
        _app.Permissions.AllowAll = false;
        var result = await _app.Send(new CreateDocumentCommand("QT-01", "X", "Quy_Trinh", "Noi_Bo"));
        Assert.Equal(ErrorType.Forbidden, result.Error.Type);
    }

    public void Dispose() => _app.Dispose();

    /// <summary>Gói RowVersion base64 cho gọn khi gọi lệnh có If-Match.</summary>
    private sealed record IVersionedDtoLike(string RowVersion);
}
