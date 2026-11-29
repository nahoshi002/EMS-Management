using System.Text;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Documents.Application;
using Ems.Modules.Documents.Application.Documents;
using Ems.Modules.Documents.Contracts;
using Ems.Modules.Documents.Domain;
using Ems.Modules.HumanResource.Application.Employees;
using Ems.Modules.Organization.Application.Departments;
using Ems.Modules.Organization.Application.Positions;
using Ems.Modules.Security.Application.Users;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.UnitTests.Documents;

/// <summary>
/// Hoàn thiện DOC (chốt 2026-11-14): sổ văn bản theo đơn vị + loại, tạo kèm tệp một bước, số nhập tay không trùng trong sổ (loại × hướng) và năm, văn bản đi cần số
/// trước khi phát hành, hạn lưu theo loại, phạm vi Department, giao xử lý (FR-DOC-003), yêu cầu xác nhận đã đọc theo phiên bản (FR-DOC-008).
/// </summary>
public sealed class RegistryTests : IDisposable
{
    private readonly TestApp _app = new();
    private Guid _kcc, _knoi, _decision, _letter, _nurse1, _nurse2, _user1, _user2;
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
        _letter = (await _app.Send(new SaveDocumentTypeCommand(null, null, "CV", "Công văn", "CV", null))).Value.Id;
    }

    private async Task<(Guid Employee, Guid User)> StaffAsync(string code, Guid department)
    {
        var position = (await _app.Send(new CreatePositionCommand(department, $"P{code}", "Điều dưỡng", 5, null))).Value.Id;
        var employee = (await _app.Send(new CreateEmployeeCommand(code, $"Điều dưỡng {code}", null, null, null, null, null))).Value.Id;
        await _app.Send(new CreateAssignmentCommand(employee, position, department, true, new DateOnly(2025, 1, 1), null));
        await _app.ApproveAsync("Employee", employee); // nhân viên đang làm việc (HR chỉ tính người Active vào đơn vị)
        var user = (await _app.Send(new CreateUserCommand(code.ToLowerInvariant(), "Employee", employee, null))).Value.Id;
        return (employee, user);
    }

    private static SaveDocumentDetailRequest Detail(Guid department, Guid type, string direction = "Outgoing", string? number = null, DateOnly? date = null,
        string? counterparty = null, string? summary = null) =>
        new(department, type, direction, number, date, null, "Normal", counterparty, summary);

    private Task<Ems.SharedKernel.Results.Result<RegistryEntryDto>> Create(string name, SaveDocumentDetailRequest detail, byte[]? file = null, string fileName = "vb.pdf") =>
        _app.Send(new CreateRegisteredDocumentCommand(null, name, "Thường", detail, fileName, new MemoryStream(file ?? Pdf(name)), null, null));

    private async Task<DocumentDto> PublishAsync(Guid documentId)
    {
        await _app.WithScope(async sp =>
        {
            var handler = sp.GetServices<IWorkflowOutcomeHandler>().Single(h => h.ResourceType == "Document");
            var current = DocumentWorkflowResource.VersionOf(await sp.GetRequiredService<IDocumentsDbContext>().Documents.SingleAsync(d => d.Id == documentId));
            await handler.ApplyAsync(new WorkflowCompletion(Guid.NewGuid(), "Document", documentId, current, WorkflowOutcome.Approved));
            return 0;
        });
        var reviewed = (await _app.Send(new GetDocumentQuery(documentId))).Value;
        var published = await _app.Send(new PublishDocumentCommand(documentId, Convert.FromBase64String(reviewed.RowVersion)));
        Assert.True(published.IsSuccess, published.IsFailure ? published.Error.Code : null);
        return published.Value;
    }

    [Fact]
    public async Task Auto_code_continues_after_the_highest_number_of_the_day()
    {
        await SeedAsync();
        // Mã tự đặt cùng tiền tố (vd nhập tay VB-…-002) làm phép "đếm + 1" sinh trùng; mã tự sinh phải đi sau số lớn nhất.
        var manual = await _app.Send(new CreateRegisteredDocumentCommand($"VB-{Today:yyyyMMdd}-002", "Văn bản tự đặt mã", "Thường", Detail(_kcc, _decision),
            "vb.pdf", new MemoryStream(Pdf("a")), null, null));
        Assert.True(manual.IsSuccess, manual.IsFailure ? manual.Error.Code : null);
        var auto = await Create("Văn bản mã tự sinh", Detail(_kcc, _decision));
        Assert.True(auto.IsSuccess, auto.IsFailure ? auto.Error.Code : null);
        Assert.Equal($"VB-{Today:yyyyMMdd}-003", auto.Value.Document.Code);
        Assert.Equal("DOC_CODE_EXISTS", (await _app.Send(new CreateRegisteredDocumentCommand($"VB-{Today:yyyyMMdd}-003", "Trùng", "Thường",
            Detail(_kcc, _decision), "vb.pdf", new MemoryStream(Pdf("b")), null, null))).Error.Code);
    }

    [Fact]
    public async Task Create_with_file_numbering_books_and_retention()
    {
        await SeedAsync();
        var created = await Create("Quyết định thành lập tổ", Detail(_kcc, _decision, summary: "Thành lập tổ chống dịch"));
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Code : null);
        Assert.StartsWith($"VB-{Today:yyyyMMdd}-", created.Value.Document.Code);
        Assert.Equal(("QD", "Quyết định", "KCC – Khoa Cấp cứu", "vb.pdf"), (created.Value.Document.Type, created.Value.TypeName, created.Value.DepartmentName, created.Value.LatestFileName));
        Assert.Equal(Today.AddYears(10), created.Value.Detail!.RetentionUntil); // loại 10 năm, chưa có ngày văn bản → tính từ hôm nay

        // Tệp không hợp lệ: không để lại văn bản rỗng.
        var before = await _app.WithScope(sp => sp.GetRequiredService<IDocumentsDbContext>().Documents.CountAsync());
        Assert.True((await Create("Tệp lạ", Detail(_kcc, _decision), "MZ\u0090"u8.ToArray(), "x.exe")).IsFailure);
        Assert.Equal(before, await _app.WithScope(sp => sp.GetRequiredService<IDocumentsDbContext>().Documents.CountAsync()));

        // Văn bản đi phải có số trước khi phát hành.
        var reviewed = await _app.WithScope(async sp =>
        {
            var handler = sp.GetServices<IWorkflowOutcomeHandler>().Single(h => h.ResourceType == "Document");
            var doc = await sp.GetRequiredService<IDocumentsDbContext>().Documents.SingleAsync(d => d.Id == created.Value.Document.Id);
            await handler.ApplyAsync(new WorkflowCompletion(Guid.NewGuid(), "Document", doc.Id, DocumentWorkflowResource.VersionOf(doc), WorkflowOutcome.Approved));
            return 0;
        });
        var current = (await _app.Send(new GetDocumentQuery(created.Value.Document.Id))).Value;
        Assert.Equal("DOC_NUMBER_REQUIRED", (await _app.Send(new PublishDocumentCommand(current.Id, Convert.FromBase64String(current.RowVersion)))).Error.Code);

        // Số không trùng trong sổ (loại × hướng) và năm; văn bản đến cùng số ở sổ khác thì được; văn bản đến cần nơi gửi.
        var date = new DateOnly(2026, 11, 2);
        Assert.True((await _app.Send(new SaveDocumentDetailCommand(current.Id, Detail(_kcc, _decision, number: "12/QĐ-KCC", date: date, summary: "Thành lập tổ chống dịch")))).IsSuccess);
        Assert.Equal("DOC_NUMBER_TAKEN", (await Create("Trùng số", Detail(_kcc, _decision, number: "12/QĐ-KCC", date: date))).Error.Code);
        Assert.True((await Create("Số năm sau", Detail(_kcc, _decision, number: "12/QĐ-KCC", date: new DateOnly(2027, 1, 5)))).IsSuccess);
        Assert.Equal("VALIDATION_FAILED", (await Create("Đến thiếu nơi gửi", Detail(_kcc, _letter, "Incoming", "12/QĐ-KCC", date))).Error.Code);
        var incoming = await Create("Công văn Sở Y tế", Detail(_kcc, _letter, "Incoming", "12/QĐ-KCC", date, "Sở Y tế"));
        Assert.True(incoming.IsSuccess, incoming.IsFailure ? incoming.Error.Code : null);
        Assert.Null(incoming.Value.Detail!.RetentionUntil); // loại không thời hạn → lưu vĩnh viễn
        Assert.Equal(Today, incoming.Value.Detail.ReceivedDate);

        var published = await PublishAsync(current.Id);
        Assert.Equal("Published", published.Status);

        // Tìm kiếm + đếm theo đơn vị/loại.
        var found = (await _app.Send(new ListRegistryQuery(new PageRequest(), "chống dịch", null, null, null, null, null, null, null, false, false))).Value;
        Assert.Equal(current.Id, Assert.Single(found.Items).Document.Id);
        var counts = (await _app.Send(new GetRegistryCountsQuery())).Value;
        Assert.Equal(3, counts.ByDepartment.Single(d => d.Id == _kcc).Count); // 3 văn bản tạo được (tệp lạ, trùng số, thiếu nơi gửi bị chặn)
        Assert.Equal(1, counts.ByType.Single(t => t.Id == _letter).Count);
        Assert.Equal(2, (await _app.Send(new ListRegistryQuery(new PageRequest(), null, null, _decision, null, null, null, null, null, false, false))).Value.TotalCount);
    }

    [Fact]
    public async Task Department_scope_shows_documents_of_that_department_only()
    {
        await SeedAsync();
        await Create("VB khoa cấp cứu", Detail(_kcc, _decision));
        var noi = (await Create("VB khoa nội", Detail(_knoi, _decision))).Value;
        _app.Permissions.Scopes[DocumentPermissions.Read] = [new PermissionScope(ScopeTypes.Department, _knoi)];
        _app.User.UserId = _user2;
        var list = (await _app.Send(new ListRegistryQuery(new PageRequest(), null, null, null, null, null, null, null, null, false, false))).Value;
        Assert.Equal(noi.Document.Id, Assert.Single(list.Items).Document.Id);
    }

    [Fact]
    public async Task Assignment_to_a_department_lets_its_staff_see_and_complete_it()
    {
        await SeedAsync();
        var doc = (await Create("Công văn triển khai", Detail(_knoi, _letter))).Value;
        var assigned = await _app.Send(new AssignDocumentCommand(doc.Document.Id, new CreateDocumentAssignmentRequest(null, _kcc, "Triển khai trong khoa", Today.AddDays(3))));
        Assert.True(assigned.IsSuccess, assigned.IsFailure ? assigned.Error.Code : null);
        Assert.Equal("KCC – Khoa Cấp cứu", assigned.Value.TargetName);
        Assert.Equal("VALIDATION_FAILED", (await _app.Send(new AssignDocumentCommand(doc.Document.Id, new CreateDocumentAssignmentRequest(_nurse1, _kcc, "x", null)))).Error.Code);

        // Nhân viên khoa Cấp cứu chỉ có quyền xem văn bản của mình nhưng vẫn thấy văn bản được giao cho khoa.
        _app.Permissions.Scopes[DocumentPermissions.Read] = [new PermissionScope(ScopeTypes.Self, null)];
        _app.Permissions.Denied.Add(DocumentPermissions.AssignmentManage);
        _app.User.UserId = _user1;
        Assert.True((await _app.Send(new GetRegistryEntryQuery(doc.Document.Id))).IsSuccess);
        var mine = Assert.Single((await _app.Send(new ListMyAssignmentsQuery())).Value);
        Assert.Equal(("Open", false), (mine.Assignment.Status, mine.Overdue));
        Assert.Equal(("vb.pdf", "application/pdf"), (mine.LatestFileName, mine.LatestMimeType)); // app di động mở tệp mới nhất
        Assert.NotNull(mine.LatestVersionId);

        _app.User.UserId = _user2; // khoa Nội không được giao
        Assert.Equal("DOC_NOT_ASSIGNEE", (await _app.Send(new CompleteAssignmentCommand(mine.Assignment.Id, "Xong"))).Error.Code);
        _app.User.UserId = _user1;
        var done = await _app.Send(new CompleteAssignmentCommand(mine.Assignment.Id, "Đã phổ biến cho toàn khoa"));
        Assert.Equal(("Done", "Đã phổ biến cho toàn khoa"), (done.Value.Assignment.Status, done.Value.Assignment.Result));
        Assert.Equal("DOC_ASSIGNMENT_CLOSED", (await _app.Send(new CompleteAssignmentCommand(mine.Assignment.Id, "Lần nữa"))).Error.Code);
    }

    [Fact]
    public async Task My_assignments_list_open_work_before_completed_work()
    {
        // Lỗi 2026-11-28: sắp theo cột trạng thái dạng chữ ("Done" < "Open") đẩy việc đang mở xuống trang cuối.
        await SeedAsync();
        var first = (await Create("Công văn cũ", Detail(_knoi, _letter))).Value;
        var second = (await Create("Công văn mới", Detail(_knoi, _letter))).Value;
        var old = (await _app.Send(new AssignDocumentCommand(first.Document.Id, new CreateDocumentAssignmentRequest(null, _kcc, "Phổ biến", null)))).Value;
        await _app.Send(new AssignDocumentCommand(second.Document.Id, new CreateDocumentAssignmentRequest(null, _kcc, "Triển khai", null)));
        _app.User.UserId = _user1;
        Assert.True((await _app.Send(new CompleteAssignmentCommand(old.Assignment.Id, "Đã phổ biến"))).IsSuccess);

        var mine = (await _app.Send(new ListMyAssignmentsQuery())).Value;
        Assert.Equal(["Open", "Done"], mine.Select(m => m.Assignment.Status));
        Assert.Equal(second.Document.Id, mine[0].Assignment.DocumentId);
    }

    [Fact]
    public async Task Read_requirements_track_confirmation_of_the_requested_version()
    {
        await SeedAsync();
        var doc = (await Create("Quy trình rửa tay", Detail(_kcc, _decision, number: "05/QĐ-KCC", date: new DateOnly(2026, 11, 1)))).Value;
        Assert.Equal("DOC_NOT_PUBLISHED", (await _app.Send(new RequireReadCommand(doc.Document.Id, new RequireReadRequest([_nurse2], null, null)))).Error.Code);
        await PublishAsync(doc.Document.Id);
        var required = (await _app.Send(new RequireReadCommand(doc.Document.Id, new RequireReadRequest([_nurse2], [_kcc], Today.AddDays(7))))).Value;
        Assert.Equal(2, required.Count);
        Assert.All(required, r => Assert.Equal((1, 0), (r.Required, r.Read)));
        Assert.Equal(2, (await _app.Send(new RequireReadCommand(doc.Document.Id, new RequireReadRequest([_nurse2], [_kcc], null)))).Value.Count); // không tạo trùng

        _app.Permissions.Scopes[DocumentPermissions.Read] = [new PermissionScope(ScopeTypes.Self, null)];
        _app.User.UserId = _user1;
        var pending = Assert.Single((await _app.Send(new ListMyReadsQuery())).Value);
        Assert.Equal("vb.pdf", pending.FileName); // app di động tải và mở đúng phiên bản được yêu cầu đọc
        Assert.True(pending.SizeBytes > 0);
        Assert.True((await _app.Send(new ConfirmDocumentReadCommand(pending.DocumentVersionId))).IsSuccess);
        Assert.Empty((await _app.Send(new ListMyReadsQuery())).Value);
        _app.User.UserId = _user2;
        Assert.Single((await _app.Send(new ListMyReadsQuery())).Value);

        _app.Permissions.Scopes.Clear();
        var progress = (await _app.Send(new ListReadRequirementsQuery(doc.Document.Id))).Value;
        Assert.Equal((1, 1), (progress.Single(r => r.Requirement.DepartmentId == _kcc).Required, progress.Single(r => r.Requirement.DepartmentId == _kcc).Read));
        Assert.Equal(0, progress.Single(r => r.Requirement.EmployeeId == _nurse2).Read);
    }

    [Fact]
    public async Task Worker_archives_documents_past_retention_notifies_department_and_report_counts()
    {
        await SeedAsync();
        // Quyết định (10 năm) ngày 2010 → hạn lưu 2020 đã qua; Công văn (vĩnh viễn) không bao giờ tự lưu trữ.
        var due = (await Create("QĐ cũ 2010", Detail(_kcc, _decision, number: "01/QĐ-KCC", date: new DateOnly(2010, 1, 5)))).Value;
        var permanent = (await Create("CV vĩnh viễn", Detail(_kcc, _letter, number: "02/CV-KCC", date: new DateOnly(2010, 1, 5)))).Value;
        var fresh = (await Create("QĐ mới", Detail(_knoi, _decision, number: "03/QĐ-KNOI", date: Today))).Value;
        Assert.Equal(new DateOnly(2020, 1, 5), due.Detail!.RetentionUntil);

        var report = (await _app.Send(new GetDocumentReportQuery(new DateOnly(2010, 1, 1), Today, null))).Value;
        Assert.Equal((3, 1), (report.Total, report.RetentionDue));
        Assert.Equal(2, report.ByDepartment.Single(d => d.Name.StartsWith("KCC")).Count);

        var archived = await _app.WithScope(sp => sp.GetRequiredService<RetentionArchiver>().RunAsync(default));
        Assert.Equal(1, archived);
        Assert.Equal("Archived", (await _app.Send(new GetDocumentQuery(due.Document.Id))).Value.Status); // nháp cũng được lưu trữ khi hết hạn
        Assert.Equal("Draft", (await _app.Send(new GetDocumentQuery(permanent.Document.Id))).Value.Status);
        Assert.Equal("Draft", (await _app.Send(new GetDocumentQuery(fresh.Document.Id))).Value.Status);
        var notified = await _app.WithScope(sp => sp.GetRequiredService<Ems.Modules.Communication.Infrastructure.Persistence.CommunicationDbContext>()
            .Notifications.Where(n => n.SourceId == due.Document.Id).Select(n => n.UserId).ToListAsync());
        Assert.Equal([_user1], notified); // người có phân công chính tại đơn vị quản lý
        Assert.Equal(0, await _app.WithScope(sp => sp.GetRequiredService<RetentionArchiver>().RunAsync(default))); // chạy lại không làm gì
        Assert.Equal(0, (await _app.Send(new GetDocumentReportQuery(new DateOnly(2010, 1, 1), Today, null))).Value.RetentionDue);
    }

    public void Dispose() => _app.Dispose();
}
