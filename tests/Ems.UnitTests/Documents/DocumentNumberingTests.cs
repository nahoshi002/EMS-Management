using System.Text;
using Ems.Modules.Documents.Application;
using Ems.Modules.Documents.Application.Documents;
using Ems.Modules.Documents.Contracts;
using Ems.Modules.Documents.Domain;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.Organization.Application.Departments;
using Ems.Modules.Organization.Application.Positions;
using Ems.Modules.Platform.Application.Definitions;
using Ems.Modules.Platform.Application.Policies;
using Ems.Modules.Platform.Application.Tasks;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.Platform.Domain;
using Ems.Modules.Security.Domain;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.UnitTests.Documents;

/// <summary>
/// TN-12 (chốt 2026-12-10): số văn bản theo mẫu của loại (Tự động / Nhập tay / Không đánh số) cấp lúc phát hành; tải tệp đính kèm theo cấu hình nơi đính kèm;
/// tự trình duyệt theo chế độ duyệt của loại (Theo cấu hình chung / Luôn duyệt / Không duyệt), không cần duyệt → phát hành ngay.
/// Sửa cùng ngày: {co_quan} = ký hiệu đơn vị ban hành của loại (bệnh viện / phòng-khoa cố định / đơn vị của văn bản), không theo khoa của nhân viên;
/// sổ số = đơn vị ban hành × năm, chung mọi loại và hướng.
/// </summary>
public sealed class DocumentNumberingTests : IDisposable
{
    private readonly TestApp _app = new();
    private Guid _kcc, _knoi, _nurse, _approver;

    private static MemoryStream Pdf(string text) => new(Encoding.UTF8.GetBytes("%PDF-1.7\n" + text));
    private async Task SeedAsync()
    {
        _app.Settings.Values[DocumentIssuing.OrganizationAbbreviationKey] = "BVHN"; // "Chữ viết tắt trong ký hiệu" = ký hiệu cơ quan
        _kcc = (await _app.Send(new CreateDepartmentCommand("KCC", "Khoa Cấp cứu", null, null, new DateOnly(2020, 1, 1), null, null))).Value.Id;
        await _app.ApproveAsync("Department", _kcc);
        _knoi = (await _app.Send(new CreateDepartmentCommand("KNOI", "Khoa Nội", null, null, new DateOnly(2020, 1, 1), null, null))).Value.Id;
        await _app.ApproveAsync("Department", _knoi);
        var position = (await _app.Send(new CreatePositionCommand(_knoi, "PDD", "Điều dưỡng", 5, null))).Value.Id;
        _nurse = (await _app.Send(new CreateEmployeeCommand("DD01", "Điều dưỡng Một", null, null, null, null, null))).Value.Id;
        await _app.Send(new CreateAssignmentCommand(_nurse, position, _knoi, true, new DateOnly(2025, 1, 1), null));
        await _app.ApproveAsync("Employee", _nurse);
        // Quy trình duyệt văn bản một cấp (người duyệt riêng) – trình được cả khi bật lẫn tắt duyệt.
        _approver = await _app.Sec(async db =>
        {
            var u = Ems.Modules.Security.Domain.Users.User.Create(_app.User.CompanyId, "duyetvb", UserType.Service, null, null);
            db.Users.Add(u);
            await db.SaveChangesAsync();
            return u.Id;
        });
        var definition = (await _app.Send(new CreateWorkflowDefinitionCommand("QT-VB", "Duyệt văn bản", "Document"))).Value;
        var draft = (await _app.Send(new CreateWorkflowVersionCommand(definition.Id,
            $$"""{ "steps": [ { "code": "CAP_1", "order": 1, "approver": { "type": "Users", "userIds": ["{{_approver}}"] } } ] }""",
            _app.Clock.Now.AddDays(-1)))).Value;
        Assert.True((await _app.Send(new ActivateWorkflowVersionCommand(draft.Id, Convert.FromBase64String(draft.RowVersion)))).IsSuccess);
    }

    private async Task<DocumentTypeDto> TypeAsync(string code, string symbol, string numberMode = "Auto", string? pattern = "{so}/{ky_hieu}-{co_quan}",
        string approvalMode = "Inherit", string issuerMode = "Company", Guid? issuerDepartment = null)
    {
        var saved = await _app.Send(new SaveDocumentTypeCommand(null, null, code, $"Loại {code}", symbol, null, numberMode, pattern, approvalMode,
            issuerMode, issuerDepartment));
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Message : null);
        return saved.Value;
    }

    private async Task Policy(string mode)
    {
        var current = (await _app.Send(new ListWorkflowPoliciesQuery())).Value.Policies.FirstOrDefault(p => p.ResourceType == "Document")?.RowVersion;
        var saved = await _app.Send(new SaveWorkflowPolicyCommand("Document", mode, null, current is null ? null : Convert.FromBase64String(current)));
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Message : null);
    }

    private async Task<RegistryEntryDto> CreateAsync(Guid type, string direction = "Internal", string? number = null, DateOnly? date = null,
        Guid? department = null)
    {
        var created = await _app.Send(new CreateRegisteredDocumentCommand(null, "Văn bản", "Thường",
            new SaveDocumentDetailRequest(department ?? _kcc, type, direction, number, date, null, "Normal", direction == "Incoming" ? "Sở Y tế" : null, null),
            "vb.pdf", Pdf(Guid.NewGuid().ToString()), null, null));
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Message : null);
        return created.Value;
    }

    /// <summary>Duyệt (áp kết quả như Worker) rồi phát hành bằng lệnh Phát hành.</summary>
    private async Task<Result<DocumentDto>> ApproveAndPublishAsync(Guid id)
    {
        await _app.ApproveAsync("Document", id);
        var reviewed = (await _app.Send(new GetDocumentQuery(id))).Value;
        return await _app.Send(new PublishDocumentCommand(id, Convert.FromBase64String(reviewed.RowVersion)));
    }

    private Task<DocumentDetail> DetailAsync(Guid id) => _app.Doc(db => db.DocumentDetails.SingleAsync(x => x.DocumentId == id));

    private Task<Result<AttachmentUploadResultDto>> UploadAsync(string context = "CER.Credential", Guid? subject = null, string? name = "Chứng chỉ – DD01") =>
        _app.Send(new UploadAttachmentCommand(context, name, subject, null, null, null, null, null, null, "chung-chi.pdf", Pdf(name ?? "x")));

    private async Task ProfileAsync(Guid type, string context = "CER.Credential", string direction = "Internal")
    {
        var saved = await _app.Send(new SaveAttachmentProfileCommand(null, null, new SaveAttachmentProfileRequest(context, type, direction, "Chứng chỉ – {ma_nv} {ten_nv}")));
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Message : null);
    }

    [Fact]
    public async Task Pattern_must_contain_sequence_and_known_tokens_only()
    {
        await SeedAsync();
        Assert.Equal("VALIDATION_FAILED", (await _app.Send(new SaveDocumentTypeCommand(null, null, "A", "A", "A", null, "Auto", null, null))).Error.Code);
        Assert.Equal("VALIDATION_FAILED", (await _app.Send(new SaveDocumentTypeCommand(null, null, "B", "B", "B", null, "Auto", "{ky_hieu}-{nam}", null))).Error.Code);
        Assert.Equal("VALIDATION_FAILED", (await _app.Send(new SaveDocumentTypeCommand(null, null, "C", "C", "C", null, "Auto", "{so}/{lạ}", null))).Error.Code);
        Assert.Equal("VALIDATION_FAILED", (await _app.Send(new SaveDocumentTypeCommand(null, null, "D", "D", "D", null, "Tu_Dong", null, null))).Error.Code);
        Assert.Equal("VALIDATION_FAILED", (await _app.Send(new SaveDocumentTypeCommand(null, null, "E", "E", "E", null, "Auto", "{so}/{don_vi}", null))).Error.Code);
        Assert.Equal("12/2026/QĐ-BVHN-KCC-03",
            DocumentNumberPattern.Render("{so}/{nam}/{ky_hieu}-{co_quan}-{don_vi_soan}-{thang}", 12, new DateOnly(2026, 3, 9), "QĐ", "BVHN", "KCC"));
        // Không gửi chế độ (client cũ) → loại mới nhập tay + theo cấu hình duyệt chung + bệnh viện ban hành.
        var legacy = (await _app.Send(new SaveDocumentTypeCommand(null, null, "CU", "Cũ", "CU", null))).Value;
        Assert.Equal(("Manual", null, "Inherit", "Company", (Guid?)null),
            (legacy.NumberMode, legacy.NumberPattern, legacy.ApprovalMode, legacy.IssuerMode, legacy.IssuerDepartmentId));
        // Phòng-khoa ban hành cố định: phải chọn đơn vị, đơn vị phải tồn tại.
        Assert.Equal("VALIDATION_FAILED", (await _app.Send(new SaveDocumentTypeCommand(null, null, "F", "F", "F", null, "Auto", "{so}/{ky_hieu}", null, "Department"))).Error.Code);
        Assert.True((await _app.Send(new SaveDocumentTypeCommand(null, null, "G", "G", "G", null, "Auto", "{so}/{ky_hieu}", null, "Department", Guid.NewGuid()))).IsFailure);
        Assert.Equal("VALIDATION_FAILED", (await _app.Send(new SaveDocumentTypeCommand(null, null, "H", "H", "H", null, "Auto", "{so}", null, "Benh_Vien"))).Error.Code);
    }

    [Fact]
    public async Task Hospital_issued_numbers_use_the_hospital_symbol_and_one_book_per_year_for_all_types_and_directions()
    {
        await SeedAsync();
        var qd = await TypeAsync("QD", "QĐ");
        var cv = await TypeAsync("CV", "CV");
        // Số nhập tay bị bỏ qua với loại tự động; chưa phát hành thì chưa có số (bản nháp hủy không làm hở số).
        var first = await CreateAsync(qd.Id, "Outgoing", number: "99/TAY", date: new DateOnly(2026, 11, 5));
        Assert.Null(first.Detail!.Number);
        var abandoned = await CreateAsync(qd.Id, "Outgoing");
        // Quyết định cho nhân viên Khoa Nội (đơn vị quản lý = Khoa Nội) vẫn mang ký hiệu bệnh viện.
        var second = await CreateAsync(qd.Id, "Outgoing", department: _knoi);
        var letter = await CreateAsync(cv.Id, "Outgoing");
        var internalDoc = await CreateAsync(qd.Id, "Internal");

        foreach (var d in new[] { first, second, letter, internalDoc })
            Assert.True((await ApproveAndPublishAsync(d.Document.Id)).IsSuccess); // văn bản đi loại tự động không cần nhập số trước
        var a = await DetailAsync(first.Document.Id);
        Assert.Equal(("1/QĐ-BVHN", 1, 2026, (Guid?)null), (a.Number, a.Sequence, a.BookYear, a.IssuerDepartmentId));
        var b = await DetailAsync(second.Document.Id);
        Assert.Equal(("2/QĐ-BVHN", _knoi), (b.Number, b.DepartmentId)); // khoa của văn bản chỉ để xếp sổ/phạm vi xem, không vào số
        Assert.Equal(_app.Clock.Now.Year, b.DocumentDate!.Value.Year); // không có ngày văn bản → ngày phát hành
        Assert.Equal("3/CV-BVHN", (await DetailAsync(letter.Document.Id)).Number); // chung sổ với QĐ
        Assert.Equal("4/QĐ-BVHN", (await DetailAsync(internalDoc.Document.Id)).Number); // nội bộ không tách dãy
        Assert.Null((await DetailAsync(abandoned.Document.Id)).Number);

        // Năm sau bắt đầu lại từ 1.
        var nextYear = await CreateAsync(cv.Id, "Outgoing", date: new DateOnly(2027, 1, 3));
        Assert.True((await ApproveAndPublishAsync(nextYear.Document.Id)).IsSuccess);
        Assert.Equal(("1/CV-BVHN", 2027), ((await DetailAsync(nextYear.Document.Id)).Number, (await DetailAsync(nextYear.Document.Id)).BookYear));
    }

    [Fact]
    public async Task Department_issuers_have_their_own_books_and_drafting_unit_is_optional()
    {
        await SeedAsync();
        var minutes = await TypeAsync("BB", "BB", issuerMode: "Document"); // khoa tự ban hành
        var notice = await TypeAsync("TB", "TB", issuerMode: "Department", issuerDepartment: _knoi); // chỉ Khoa Nội ban hành
        var decision = await TypeAsync("QD", "QĐ", pattern: "{so}/{ky_hieu}-{co_quan}-{don_vi_soan}"); // bệnh viện + đơn vị soạn thảo

        var bbKcc1 = await CreateAsync(minutes.Id, department: _kcc);
        var bbKnoi = await CreateAsync(minutes.Id, department: _knoi);
        var bbKcc2 = await CreateAsync(minutes.Id, department: _kcc);
        var tb = await CreateAsync(notice.Id, department: _kcc);
        var qd = await CreateAsync(decision.Id, "Outgoing", department: _kcc);
        foreach (var d in new[] { bbKcc1, bbKnoi, bbKcc2, tb, qd })
            Assert.True((await ApproveAndPublishAsync(d.Document.Id)).IsSuccess);

        Assert.Equal(("1/BB-KCC", (Guid?)_kcc), ((await DetailAsync(bbKcc1.Document.Id)).Number, (await DetailAsync(bbKcc1.Document.Id)).IssuerDepartmentId));
        Assert.Equal("1/BB-KNOI", (await DetailAsync(bbKnoi.Document.Id)).Number);
        Assert.Equal("2/BB-KCC", (await DetailAsync(bbKcc2.Document.Id)).Number);
        Assert.Equal("2/TB-KNOI", (await DetailAsync(tb.Document.Id)).Number); // sổ Khoa Nội dùng chung mọi loại; văn bản do KCC quản lý vẫn ký hiệu KNOI
        Assert.Equal("1/QĐ-BVHN-KCC", (await DetailAsync(qd.Document.Id)).Number);
    }

    [Fact]
    public async Task Hospital_symbol_must_be_configured_before_publishing_with_co_quan()
    {
        await SeedAsync();
        _app.Settings.Values[DocumentIssuing.OrganizationAbbreviationKey] = " ";
        var qd = await TypeAsync("QD", "QĐ");
        var draft = await CreateAsync(qd.Id, "Outgoing");
        var published = await ApproveAndPublishAsync(draft.Document.Id);
        Assert.Equal(RegistryErrors.IssuerSymbolMissing.Code, published.Error.Code);
        Assert.Null((await DetailAsync(draft.Document.Id)).Number);
        Assert.Equal("Reviewed", (await _app.Send(new GetDocumentQuery(draft.Document.Id))).Value.Status);
        // Mẫu không dùng {co_quan} thì không cần ký hiệu cơ quan.
        var plain = await TypeAsync("CV", "CV", pattern: "{so}/{ky_hieu}");
        var letter = await CreateAsync(plain.Id, "Outgoing");
        Assert.True((await ApproveAndPublishAsync(letter.Document.Id)).IsSuccess);
        Assert.Equal("1/CV", (await DetailAsync(letter.Document.Id)).Number);
    }

    [Fact]
    public async Task Changing_the_pattern_keeps_issued_numbers_and_skips_strings_taken_by_manual_numbers()
    {
        await SeedAsync();
        var qd = await TypeAsync("QD", "QĐ", pattern: "{so}/{ky_hieu}");
        var a = await CreateAsync(qd.Id, "Outgoing");
        Assert.True((await ApproveAndPublishAsync(a.Document.Id)).IsSuccess);
        Assert.Equal("1/QĐ", (await DetailAsync(a.Document.Id)).Number);

        // Tạm chuyển nhập tay, ghi số "2/QĐ-BVHN" bằng tay rồi quay lại tự động với mẫu mới: số đã cấp giữ nguyên, số sinh trùng chuỗi tay → lấy số kế tiếp.
        var current = (await _app.Send(new ListDocumentTypesQuery(false))).Value.Single(t => t.Id == qd.Id);
        current = (await _app.Send(new SaveDocumentTypeCommand(qd.Id, V2(current), "QD", current.Name, "QĐ", null, "Manual", null, "Inherit"))).Value;
        var manual = await CreateAsync(qd.Id, "Outgoing", number: "2/QĐ-BVHN", date: _app.Clock.GetLocalToday());
        Assert.True((await ApproveAndPublishAsync(manual.Document.Id)).IsSuccess);
        Assert.True((await _app.Send(new SaveDocumentTypeCommand(qd.Id, V2(current), "QD", current.Name, "QĐ", null, "Auto", "{so}/{ky_hieu}-{co_quan}", "Inherit"))).IsSuccess);
        var b = await CreateAsync(qd.Id, "Outgoing");
        Assert.True((await ApproveAndPublishAsync(b.Document.Id)).IsSuccess);
        Assert.Equal("1/QĐ", (await DetailAsync(a.Document.Id)).Number);
        Assert.Equal(("3/QĐ-BVHN", 3), ((await DetailAsync(b.Document.Id)).Number, (await DetailAsync(b.Document.Id)).Sequence));
    }

    private static byte[] V2(DocumentTypeDto dto) => Convert.FromBase64String(dto.RowVersion);

    [Fact]
    public async Task None_mode_publishes_without_number_and_manual_mode_still_requires_one_for_outgoing()
    {
        await SeedAsync();
        var none = await TypeAsync("BM", "BM", numberMode: "None", pattern: null);
        var manual = await TypeAsync("CV", "CV", numberMode: "Manual", pattern: null);
        var form = await CreateAsync(none.Id, "Outgoing", number: "5/BM", date: new DateOnly(2026, 11, 5));
        Assert.True((await ApproveAndPublishAsync(form.Document.Id)).IsSuccess);
        Assert.Null((await DetailAsync(form.Document.Id)).Number);
        var letter = await CreateAsync(manual.Id, "Outgoing");
        Assert.Equal("DOC_NUMBER_REQUIRED", (await ApproveAndPublishAsync(letter.Document.Id)).Error.Code);
        // Văn bản đến luôn giữ số gốc nhập tay kể cả loại tự động.
        var qd = await TypeAsync("QD", "QĐ");
        var incoming = await CreateAsync(qd.Id, "Incoming", number: "123/SYT", date: new DateOnly(2026, 11, 1));
        Assert.Equal("123/SYT", incoming.Detail!.Number);
    }

    [Fact]
    public async Task Attachment_needs_a_configured_location_and_create_permission()
    {
        await SeedAsync();
        Assert.Equal("DOC_ATTACHMENT_PROFILE_MISSING", (await UploadAsync()).Error.Code);
        var type = await TypeAsync("CC", "CC");
        Assert.Equal("VALIDATION_FAILED", (await _app.Send(new SaveAttachmentProfileCommand(null, null,
            new SaveAttachmentProfileRequest("KHONG.CO", type.Id, "Internal", "x")))).Error.Code);
        await ProfileAsync(type.Id);
        Assert.Equal("DOC_ATTACHMENT_PROFILE_EXISTS", (await _app.Send(new SaveAttachmentProfileCommand(null, null,
            new SaveAttachmentProfileRequest("CER.Credential", type.Id, "Internal", "y")))).Error.Code);

        // Sửa cấu hình cần quyền quản lý loại văn bản; tải tệp cần quyền tạo văn bản.
        _app.Permissions.AllowAll = false;
        _app.Permissions.Granted.Add(DocumentPermissions.Create);
        Assert.Equal(ErrorType.Forbidden, (await _app.Send(new SaveAttachmentProfileCommand(null, null,
            new SaveAttachmentProfileRequest("HR.Contract", type.Id, "Internal", "z")))).Error.Type);
        Assert.True((await _app.Send(new GetAttachmentProfileQuery("CER.Credential"))).IsSuccess);
        _app.Permissions.Granted.Clear();
        Assert.Equal(ErrorType.Forbidden, (await UploadAsync()).Error.Type);

        // Ngừng cấu hình → nơi đính kèm quay về hộp tạo văn bản đầy đủ.
        _app.Permissions.AllowAll = true;
        var profile = (await _app.Send(new GetAttachmentProfileQuery("CER.Credential"))).Value;
        Assert.True((await _app.Send(new SetAttachmentProfileActiveCommand(profile.Profile.Id, Convert.FromBase64String(profile.RowVersion), false))).IsSuccess);
        Assert.Equal("DOC_ATTACHMENT_PROFILE_MISSING", (await _app.Send(new GetAttachmentProfileQuery("CER.Credential"))).Error.Code);
    }

    [Fact]
    public async Task Attachment_without_approval_is_published_and_numbered_at_once_by_an_uploader_with_create_permission_only()
    {
        await SeedAsync();
        await Policy("Off");
        var type = await TypeAsync("CC", "CC");
        await ProfileAsync(type.Id);
        _app.Permissions.AllowAll = false;
        _app.Permissions.Granted.Add(DocumentPermissions.Create);

        var uploaded = await UploadAsync(subject: _nurse);
        Assert.True(uploaded.IsSuccess, uploaded.IsFailure ? uploaded.Error.Message : null);
        Assert.Equal(AttachmentOutcomes.Published, uploaded.Value.Outcome);
        Assert.Equal("Published", uploaded.Value.Entry.Document.Status);
        // Ví dụ của chủ dự án: chứng chỉ của nhân viên Khoa Nội do bệnh viện ban hành → ký hiệu BVHN; Khoa Nội chỉ là đơn vị quản lý.
        Assert.Equal("1/CC-BVHN", uploaded.Value.Entry.Detail!.Number);
        Assert.Equal(("Chứng chỉ – DD01", "CER.Credential", _knoi), (uploaded.Value.Entry.Document.Name, uploaded.Value.Entry.Detail.AttachmentContext,
            uploaded.Value.Entry.Detail.DepartmentId));
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(a => a.Action == "Auto_Publish")));
        Assert.True(await _app.Sys(db => db.AuditLogs.AnyAsync(a => a.Action == "Auto_Approve")));
    }

    [Fact]
    public async Task Attachment_needing_approval_waits_then_is_published_with_a_number_after_approval()
    {
        await SeedAsync();
        await Policy("Workflow");
        var type = await TypeAsync("CC", "CC");
        await ProfileAsync(type.Id);

        var uploaded = (await UploadAsync(subject: _nurse)).Value;
        Assert.Equal(AttachmentOutcomes.PendingApproval, uploaded.Outcome);
        Assert.Equal("Draft", uploaded.Entry.Document.Status);
        Assert.Null(uploaded.Entry.Detail!.Number);

        var task = await _app.Sys(db => db.WorkflowTasks.SingleAsync());
        _app.User.UserId = _approver;
        Assert.True((await _app.Send(new DecideWorkflowTaskCommand(task.Id, WorkflowTaskDecision.Approved, null))).IsSuccess);
        await _app.RunWorkflowOutboxAsync();
        var document = await _app.Doc(db => db.Documents.SingleAsync(d => d.Id == uploaded.Entry.Document.Id));
        Assert.Equal(DocumentStatus.Published, document.Status);
        Assert.Equal(("1/CC-BVHN", _knoi), ((await DetailAsync(document.Id)).Number, (await DetailAsync(document.Id)).DepartmentId));
    }

    [Fact]
    public async Task Type_approval_mode_overrides_the_document_policy_and_signing_required_stops_before_publish()
    {
        await SeedAsync();
        var never = await TypeAsync("KD", "KD", approvalMode: "Never");
        var always = await TypeAsync("QD", "QĐ", approvalMode: "Always");
        await ProfileAsync(never.Id, "HR.Contract");
        await ProfileAsync(always.Id, "HR.Decision");

        await Policy("Workflow");
        Assert.Equal(AttachmentOutcomes.Published, (await UploadAsync("HR.Contract", _nurse, "Hợp đồng")).Value.Outcome); // Không duyệt thắng "bật duyệt"
        await Policy("Off");
        Assert.Equal(AttachmentOutcomes.PendingApproval, (await UploadAsync("HR.Decision", _nurse, "Quyết định")).Value.Outcome); // Luôn duyệt thắng "tắt duyệt"

        // Lệnh Trình thường cũng theo chế độ của loại.
        await Policy("Workflow");
        var draft = await CreateAsync(never.Id);
        var submitted = await _app.Send(new SubmitDocumentCommand(draft.Document.Id));
        Assert.Equal("Approved", submitted.Value.Status);
        Assert.Equal("Reviewed", (await _app.Send(new GetDocumentQuery(draft.Document.Id))).Value.Status);

        // Trình ký bắt buộc → dừng ở Đã duyệt, chờ ký, chưa có số.
        _app.Settings.Values[WorkflowSettingKeys.DocumentSigningMode] = "Required";
        var signing = (await UploadAsync("HR.Contract", _nurse, "Hợp đồng 2")).Value;
        Assert.Equal((AttachmentOutcomes.AwaitingSignature, "Reviewed"), (signing.Outcome, signing.Entry.Document.Status));
        Assert.Null(signing.Entry.Detail!.Number);
    }

    public void Dispose() => _app.Dispose();
}
