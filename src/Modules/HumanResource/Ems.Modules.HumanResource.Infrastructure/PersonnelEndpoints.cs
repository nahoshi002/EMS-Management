using Ems.BuildingBlocks.Web.Security;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Infrastructure;
using Ems.BuildingBlocks.Infrastructure.Jobs;
using Ems.BuildingBlocks.Infrastructure.Security;
using Ems.BuildingBlocks.Web.Http;
using Ems.BuildingBlocks.Web.Modules;
using Ems.Modules.HumanResource.Application.Credentials;
using Ems.Modules.HumanResource.Application.Personnel;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.HumanResource.Domain;
using Ems.Modules.Organization.Contracts;
using Ems.Modules.Platform.Contracts;
using Ems.SharedKernel.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ems.Modules.HumanResource.Infrastructure;

/// <summary>HR GĐ 3 (UI-HR-02/03, API-HR-07) và CER (API-CER-01..06, UI-CER-01..03) – chốt 2026-11-12.</summary>
internal static class PersonnelEndpoints
{
    private const string Prefix = ModuleExtensions.ApiPrefix;

    private static Microsoft.AspNetCore.Http.HttpResults.Results<Microsoft.AspNetCore.Http.HttpResults.Accepted<WorkflowInstanceDto>, Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult> Accepted(HttpContext http, Result<WorkflowInstanceDto> result) =>
        result.ToAccepted(http, x => $"{ModuleExtensions.ApiPrefix}/Workflow_Instance/{x.Id}");

    /// <summary>Trả ảnh (không lưu đệm dùng chung – ảnh là dữ liệu cá nhân); ETag = mã ảnh để web làm mới khi đổi ảnh.</summary>
    private const long IdentityImageMaxBytes = 6L * 1024 * 1024;

    /// <summary>Ảnh CCCD theo tên trường; thiếu/rỗng/quá 6 MB → null.</summary>
    private static async Task<byte[]?> ImageAsync(IFormCollection form, string name, CancellationToken ct)
    {
        var file = form.Files.GetFile(name);
        if (file is null || file.Length == 0 || file.Length > IdentityImageMaxBytes) return null;
        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, ct);
        return buffer.ToArray();
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static IResult PhotoResult(HttpContext http, Result<EmployeePhotoFile> result)
    {
        // Chưa có ảnh là trạng thái bình thường (thanh tiêu đề hỏi ở mọi trang) → 204, không phải lỗi 404.
        if (result.IsFailure && result.Error.Code == PhotoErrors.NoPhoto.Code) return Results.NoContent();
        if (result.IsFailure) return ProblemFactory.ToResult(http, result.Error);
        http.Response.Headers.CacheControl = "private, no-cache";
        http.Response.Headers.ETag = $"\"{result.Value.PhotoId:N}\"";
        return Results.File(result.Value.Content, result.Value.ContentType);
    }

    public static void Map(IEndpointRouteBuilder api)
    {
        var employees = api.MapResource("Employee", "HR");
        employees.MapGet("/{id:guid}/Contracts", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListContractsQuery(id), ct)).ToOk(http))
            .WithSummary("FR-HR-003 · Hợp đồng và phụ lục của nhân viên");
        employees.MapGet("/{id:guid}/Decisions", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListDecisionsQuery(id), ct)).ToOk(http))
            .WithSummary("FR-HR-002/006 · Quyết định (hồ sơ hạn chế chỉ quyền riêng/chính nhân viên)");
        employees.MapGet("/{id:guid}/Offboarding", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GetOffboardingQuery(id), ct)).ToOk(http))
            .WithSummary("FR-HR-007 · Checklist bàn giao và khoản còn treo (AST, FIN, IAM)");
        employees.MapPost("/{id:guid}/Offboarding/Close", async (Guid id, CloseOffboardingRequest? b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CloseOffboardingCommand(id, b?.Note), ct)).ToOk(http))
            .WithSummary("C3 · Đóng hồ sơ nghỉ việc: chặn khi còn việc mở, thiết bị chưa thu, tạm ứng chưa quyết toán; ghi nhật ký và khóa tài khoản (Outbox)");

        // C2 (chốt 2026-12-12): việc tiếp nhận nhân viên mới tự tạo khi duyệt hồ sơ/hợp đồng.
        var hiring = api.MapResource("Employee_Hiring_Task", "HR");
        hiring.MapGet("/", async ([FromQuery(Name = "Employee_ID")] Guid? employeeId, [FromQuery(Name = "Mine")] bool? mine,
                    [FromQuery(Name = "Open_Only")] bool? openOnly, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListHiringTasksQuery(employeeId, mine ?? false, openOnly ?? false), ct)).ToOk(http))
            .WithSummary("C2 · Việc tiếp nhận: của tôi (Mine) hoặc của nhân viên trong phạm vi quyền");
        hiring.MapPost("/{id:guid}/Complete", (Guid id, CompleteHiringTaskRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new CompleteHiringTaskCommand(id, v, b.EvidenceDocumentId), ct))
            .WithSummary("C2 · Đánh dấu xong việc tiếp nhận (If-Match)");
        hiring.MapPost("/{id:guid}/Waive", (Guid id, PersonnelReasonRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new WaiveHiringTaskCommand(id, v, b.Reason), ct))
            .WithSummary("C2 · Miễn việc tiếp nhận có lý do (If-Match)");

        var contracts = api.MapResource("Employee_Contract", "HR");
        contracts.MapPost("/", async (CreateContractRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CreateContractCommand(b.EmployeeId, b.ParentContractId, b.Number, b.Type, b.EffectiveFrom, b.EffectiveTo, b.DocumentId), ct))
                .ToCreated(http, x => $"{Prefix}/Employee_Contract/{x.Id}"))
            .WithSummary("API-HR-07 · Hợp đồng hoặc phụ lục/gia hạn (nháp)");
        contracts.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
            (await sender.Send(new GetContractQuery(id), ct)).ToOkWithETag(http));
        contracts.MapPatch("/{id:guid}", (Guid id, UpdateContractRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new UpdateContractCommand(id, v, b.Number, b.Type, b.EffectiveFrom, b.EffectiveTo, b.DocumentId), ct))
            .WithSummary("Sửa hợp đồng nháp (If-Match)");
        contracts.MapPost("/{id:guid}/Submit", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                Accepted(http, await sender.Send(new SubmitContractCommand(id), ct)))
            .WithSummary("SQ01 · Trình hợp đồng qua SYS (cần văn bản ký) (202)");
        contracts.MapPost("/{id:guid}/Terminate", (Guid id, PersonnelReasonRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new TerminateContractCommand(id, v, b.Reason), ct))
            .WithSummary("Chấm dứt hợp đồng có lý do (If-Match)");

        var decisions = api.MapResource("Employee_Decision", "HR");
        decisions.MapPost("/", async (CreateDecisionRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CreateDecisionCommand(b.EmployeeId, b.Type, b.Number, b.EffectiveDate, b.DocumentId), ct))
                .ToCreated(http, x => $"{Prefix}/Employee_Decision/{x.Decision.Id}"))
            .WithSummary("FR-HR-002/006 · Quyết định nháp");
        decisions.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
            (await sender.Send(new GetDecisionQuery(id), ct)).ToOkWithETag(http));
        decisions.MapPatch("/{id:guid}", (Guid id, UpdateDecisionRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
            sender.SendVersionedAsync(http, v => new UpdateDecisionCommand(id, v, b.Type, b.Number, b.EffectiveDate, b.DocumentId), ct));
        decisions.MapPost("/{id:guid}/Submit", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                Accepted(http, await sender.Send(new SubmitDecisionCommand(id), ct)))
            .WithSummary("Trình quyết định qua SYS (202); nghỉ việc được duyệt → checklist bàn giao");
        decisions.MapPost("/{id:guid}/Cancel", (Guid id, PersonnelReasonRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
            sender.SendVersionedAsync(http, v => new CancelDecisionCommand(id, v, b.Reason), ct));

        var evaluations = api.MapResource("Employee_Evaluation", "HR");
        evaluations.MapGet("/", async ([FromQuery(Name = "Employee_ID")] Guid? employeeId, [FromQuery(Name = "Mine")] bool? mine, ISender sender,
                HttpContext http, CancellationToken ct) => (await sender.Send(new ListEvaluationsQuery(employeeId, mine == true), ct)).ToOk(http))
            .WithSummary("FR-HR-005 · Đánh giá (Mine=true: việc tôi được giao đánh giá)");
        evaluations.MapPost("/", async (OpenEvaluationRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new OpenEvaluationCommand(b.EmployeeId, b.Period, b.EvaluatorEmployeeId), ct))
                .ToCreated(http, x => $"{Prefix}/Employee_Evaluation/{x.Evaluation.Id}"))
            .WithSummary("Mở kỳ đánh giá, giao người đánh giá");
        evaluations.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
            (await sender.Send(new GetEvaluationQuery(id), ct)).ToOkWithETag(http));
        evaluations.MapPost("/{id:guid}/Record", (Guid id, RecordEvaluationRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new RecordEvaluationCommand(id, v, b.Goals, b.Result), ct))
            .WithSummary("Người được giao ghi mục tiêu và kết quả (If-Match)");
        evaluations.MapPost("/{id:guid}/Submit", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                Accepted(http, await sender.Send(new SubmitEvaluationCommand(id), ct)))
            .WithSummary("Trình kết quả qua SYS (202); duyệt xong khóa kết quả");
        evaluations.MapPost("/{id:guid}/Cancel", (Guid id, PersonnelReasonRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
            sender.SendVersionedAsync(http, v => new CancelEvaluationCommand(id, v, b.Reason), ct));

        var tasks = api.MapResource("Offboarding_Task", "HR");
        tasks.MapPost("/", async (CreateOffboardingTaskRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CreateOffboardingTaskCommand(b.EmployeeId, b.Type, b.OwnerEmployeeId, b.DueDate), ct))
                .ToCreated(http, x => $"{Prefix}/Offboarding_Task/{x.Id}"))
            .WithSummary("Thêm việc bàn giao");
        tasks.MapPost("/{id:guid}/Complete", (Guid id, CompleteOffboardingTaskRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new CompleteOffboardingTaskCommand(id, v, b.EvidenceDocumentId), ct))
            .WithSummary("Đánh dấu xong kèm bằng chứng DOC (If-Match)");
        tasks.MapPost("/{id:guid}/Waive", (Guid id, PersonnelReasonRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new WaiveOffboardingTaskCommand(id, v, b.Reason), ct))
            .WithSummary("Miễn việc có lý do (If-Match)");

        // FR-HR-002, UAT-017 (chốt 2026-11-13): theo dõi thử việc + checklist tiếp nhận.
        var probations = api.MapResource("Employee_Probation", "HR");
        probations.MapGet("/", async ([FromQuery(Name = "Status")] EmployeeProbationStatus? status, [FromQuery(Name = "Employee_ID")] Guid? employeeId,
                    [FromQuery(Name = "Ending_Within_Days")] int? endingWithinDays, [FromQuery(Name = "Mine")] bool? mine, ISender sender, HttpContext http,
                    CancellationToken ct) =>
                (await sender.Send(new ListProbationsQuery(status, employeeId, endingWithinDays, mine == true), ct)).ToOk(http))
            .WithSummary("FR-HR-002 · Đợt thử việc (Ending_Within_Days: sắp hết hạn; Mine=true: tôi hướng dẫn)");
        probations.MapPost("/", async (OpenProbationRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new OpenProbationCommand(b.EmployeeId, b.MentorEmployeeId, b.StartDate, b.PlannedEndDate), ct))
                .ToCreated(http, x => $"{Prefix}/Employee_Probation/{x.Probation.Id}"))
            .WithSummary("Mở thử việc, giao người hướng dẫn; tạo checklist tiếp nhận từ mẫu cấu hình");
        probations.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
            (await sender.Send(new GetProbationQuery(id), ct)).ToOkWithETag(http));
        probations.MapPatch("/{id:guid}", (Guid id, UpdateProbationRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new UpdateProbationCommand(id, v, b.MentorEmployeeId, b.PlannedEndDate, b.Reason), ct))
            .WithSummary("Đổi người hướng dẫn / gia hạn (đổi ngày kết thúc cần lý do) (If-Match)");
        probations.MapPost("/{id:guid}/Conclude", (Guid id, ConcludeProbationRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new ConcludeProbationCommand(id, v, b.DecisionId, b.EvaluationId), ct))
            .WithSummary("UAT-017 · Ghi kết luận: quyết định đã duyệt (+ đánh giá đã duyệt khi đạt); đổi trạng thái tới ngày hiệu lực (If-Match)");
        probations.MapPost("/{id:guid}/Cancel", (Guid id, PersonnelReasonRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new CancelProbationCommand(id, v, b.Reason), ct))
            .WithSummary("Hủy đợt thử việc chưa kết luận, có lý do (If-Match)");

        // FR-HR-008, UAT-024 (chốt 2026-11-13): tự phục vụ – hồ sơ của tôi, đề nghị sửa thông tin duyệt qua SYS.
        var myProfile = api.MapResource("My_Profile", "HR");
        myProfile.MapGet("/", async (ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GetMyProfileQuery(), ct)).ToOk(http))
            .WithSummary("FR-HR-008 · Hồ sơ của tôi (theo tài khoản gắn nhân viên, không cần quyền HR)");

        // Ảnh đại diện (chốt 2026-11-14): tự tải áp dụng ngay, giữ lịch sử; Nhân sự thay/gỡ trong phạm vi HR.Employee.Update.
        myProfile.MapGet("/Photo", async (ISender sender, HttpContext http, CancellationToken ct) =>
                PhotoResult(http, await sender.Send(new GetMyPhotoQuery(), ct)))
            .WithSummary("Ảnh đại diện của tôi (204 nếu chưa có)");
        myProfile.MapPost("/Photo", async (IFormFile file, ISender sender, HttpContext http, CancellationToken ct) =>
                {
                    await using var content = file.OpenReadStream();
                    return (await sender.Send(new UploadMyPhotoCommand(content), ct)).ToOk(http);
                })
            .DisableAntiforgery() // API dùng Bearer token, không dùng cookie
            .WithMetadata(new RequestSizeLimitAttribute(3L * 1024 * 1024))
            .WithSummary("Tải ảnh đại diện của tôi (multipart: file; JPEG/PNG/WebP ≤ 2 MB) – áp dụng ngay, ảnh cũ giữ lịch sử");
        myProfile.MapPost("/Photo/Remove", async (ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new RemoveMyPhotoCommand(), ct)).ToOk(http))
            .WithSummary("Gỡ ảnh đại diện của tôi");
        // Lỗi UI 2026-11-22: màn nghiệp vụ hiện tên người phụ trách/người duyệt thay vì mã tài khoản.
        var personNames = api.MapResource("Person_Name", "HR");
        personNames.MapGet("/Search", async ([FromQuery(Name = "Search")] string? search, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new SearchPersonNamesQuery(search), ct)).ToOk(http))
            .WithSummary("Tìm người để giao việc: tài khoản nội bộ đang hoạt động theo mã/họ tên nhân viên hoặc tên đăng nhập (≥ 2 ký tự, tối đa 20; chỉ trả họ tên)");
        personNames.MapGet("/", async ([FromQuery(Name = "Ids")] Guid[]? ids, ISender sender, HttpContext http,
                CancellationToken ct) => (await sender.Send(new ListPersonNamesQuery(ids ?? []), ct)).ToOk(http))
            .WithSummary("Tên hiển thị của các tài khoản (Ids lặp lại, tối đa 100; chỉ cần đăng nhập, chỉ trả họ tên)");

        var employeePhoto = api.MapResource("Employee", "HR");
        employeePhoto.MapGet("/{id:guid}/Photo", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                PhotoResult(http, await sender.Send(new GetEmployeePhotoQuery(id), ct)))
            .WithSummary("Ảnh đại diện nhân viên (chính nhân viên hoặc HR.Employee.Read trong phạm vi; 204 nếu chưa có)");
        employeePhoto.MapPost("/{id:guid}/Photo", async (Guid id, IFormFile file, ISender sender, HttpContext http, CancellationToken ct) =>
                {
                    await using var content = file.OpenReadStream();
                    return (await sender.Send(new UploadEmployeePhotoCommand(id, content), ct)).ToOk(http);
                })
            .DisableAntiforgery()
            .WithMetadata(new RequestSizeLimitAttribute(3L * 1024 * 1024))
            .RequirePermissionOf<UploadEmployeePhotoCommand>() // 403 trước kiểm định dạng/tệp (rà soát bảo mật)
            .WithSummary("Nhân sự thay ảnh đại diện của nhân viên (HR.Employee.Update trong phạm vi)");
        employeePhoto.MapPost("/{id:guid}/Photo/Remove", async (Guid id, PersonnelReasonRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new RemoveEmployeePhotoCommand(id, b.Reason), ct)).ToOk(http))
            .WithSummary("Nhân sự gỡ ảnh không phù hợp (bắt buộc lý do)");

        var changes = api.MapResource("Employee_Change_Request", "HR");
        // Tài khoản nhận lương (bước 7 – 2026-12-06): khai qua đề nghị sửa thông tin; tra tên qua ngân hàng nếu đã cấu hình kết nối.
        changes.MapPost("/Bank_Account", async (SubmitBankAccountRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                {
                    var result = await sender.Send(new SubmitBankAccountCommand(b.BankCode, b.AccountNumber, b.HolderName, b.Reason), ct);
                    return result.IsFailure ? ProblemFactory.ToResult(http, result.Error)
                        : Results.Created($"{Prefix}/Employee_Change_Request/{result.Value.ChangeRequestId}/Bank_Account", result.Value);
                })
            .Produces<EmployeeBankAccountViewDto>(StatusCodes.Status201Created)
            .WithSummary("Khai tài khoản nhận lương – lập đề nghị sửa thông tin (nháp, cần chứng từ có tên chủ tài khoản); tên chủ TK khác họ tên chỉ cảnh báo");
        changes.MapGet("/{id:guid}/Bank_Account", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GetChangeRequestBankAccountQuery(id), ct)).ToOk(http))
            .WithSummary("Tài khoản nhận lương đi kèm đề nghị (số TK che khi không có HR.Employee.BankAccount)");
        var bankList = api.MapResource("Bank", "HR");
        bankList.MapGet("/", async (ISender sender, HttpContext http, CancellationToken ct) => (await sender.Send(new ListBanksQuery(), ct)).ToOk(http))
            .WithSummary("Danh mục ngân hàng trả lương + tình trạng kết nối API (không có khóa)");
        myProfile.MapGet("/Bank_Account", async (ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GetMyBankAccountsQuery(), ct)).ToOk(http))
            .WithSummary("Tài khoản nhận lương của tôi (đang dùng, chờ duyệt, lịch sử)");
        employeePhoto.MapGet("/{id:guid}/Bank_Account", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListEmployeeBankAccountsQuery(id), ct)).ToOk(http))
            .WithSummary("Tài khoản nhận lương của nhân viên (HR.Employee.Read; số TK che khi không có HR.Employee.BankAccount)");
        changes.MapGet("/", async ([FromQuery(Name = "Employee_ID")] Guid? employeeId, [FromQuery(Name = "Status")] EmployeeChangeRequestStatus? status,
                    ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListChangeRequestsQuery(employeeId, status), ct)).ToOk(http))
            .WithSummary("FR-HR-008 · Đề nghị sửa thông tin của nhân viên trong phạm vi HR.Employee.Read");
        changes.MapPost("/", async (SaveChangeRequestRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CreateMyChangeRequestCommand(b.Changes, b.Reason), ct))
                .ToCreated(http, x => $"{Prefix}/Employee_Change_Request/{x.Request.Id}"))
            .WithSummary("FR-HR-008 · Nhân viên lập đề nghị sửa thông tin của mình (nháp)");
        changes.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
            (await sender.Send(new GetChangeRequestQuery(id), ct)).ToOkWithETag(http));
        changes.MapPatch("/{id:guid}", (Guid id, SaveChangeRequestRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new UpdateMyChangeRequestCommand(id, v, b.Changes, b.Reason), ct))
            .WithSummary("Sửa đề nghị nháp (If-Match)");
        changes.MapPost("/{id:guid}/Evidence", async (Guid id, IFormFile file, ISender sender, HttpContext http, CancellationToken ct) =>
                {
                    await using var content = file.OpenReadStream();
                    return (await sender.Send(new AttachChangeRequestEvidenceCommand(id, file.FileName, content), ct)).ToOk(http);
                })
            .DisableAntiforgery() // API dùng Bearer token, không dùng cookie
            .WithMetadata(new RequestSizeLimitAttribute(30L * 1024 * 1024))
            .WithSummary("UAT-024 · Tải chứng từ (multipart: file) – hệ thống tạo văn bản DOC liên kết với đề nghị");
        changes.MapGet("/{id:guid}/Evidence", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
            {
                var result = await sender.Send(new GetChangeRequestEvidenceQuery(id), ct);
                if (result.IsFailure) return ProblemFactory.ToResult(http, result.Error);
                http.Response.Headers.CacheControl = "no-store";
                return Results.File(result.Value.Content, result.Value.MimeType, result.Value.FileName);
            })
            .WithSummary("Xem chứng từ (người lập hoặc người xem được hồ sơ nhân viên)");
        changes.MapPost("/{id:guid}/Submit", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                Accepted(http, await sender.Send(new SubmitMyChangeRequestCommand(id), ct)))
            .WithSummary("Trình duyệt qua SYS (202); duyệt xong mới đổi hồ sơ gốc");
        changes.MapPost("/{id:guid}/Cancel", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new CancelMyChangeRequestCommand(id, v), ct))
            .WithSummary("Hủy đề nghị nháp (If-Match)");

        // Xác thực CCCD (bước 6 – chủ dự án chốt 2026-12-06): QR + ảnh hai mặt → đề nghị sửa thông tin, Nhân sự duyệt qua SYS.
        changes.MapPost("/Identity", async (HttpRequest request, ISender sender, HttpContext http, CancellationToken ct) =>
            {
                if (!request.HasFormContentType) return ProblemFactory.ToResult(http, IdentityCheckErrors.PhotosRequired);
                var form = await request.ReadFormAsync(ct);
                var front = await ImageAsync(form, "front", ct);
                var back = await ImageAsync(form, "back", ct);
                if (front is null || back is null) return ProblemFactory.ToResult(http, IdentityCheckErrors.PhotosRequired); // C4
                var update = !bool.TryParse(form["updateProfile"], out var flag) || flag;
                var result = await sender.Send(new SubmitIdentityCheckCommand(NullIfEmpty(form["qr"]), front, back, update, NullIfEmpty(form["reason"])), ct);
                return result.IsFailure ? ProblemFactory.ToResult(http, result.Error) : Results.Created($"{Prefix}/Employee_Change_Request/{result.Value.ChangeRequestId}/Identity", result.Value);
            })
            .DisableAntiforgery() // API dùng Bearer token, không dùng cookie
            .WithMetadata(new RequestSizeLimitAttribute(2 * IdentityImageMaxBytes + 64 * 1024))
            .Produces<IdentityCheckViewDto>(StatusCodes.Status201Created)
            .WithSummary("Xác thực CCCD (multipart: front, back – JPEG/PNG ≤ 6 MB; qr = chuỗi QR quét trên app, tùy chọn; updateProfile; reason) – lập đề nghị " +
                         "sửa thông tin (nháp) kèm ảnh làm chứng từ; không có qr thì máy chủ đọc QR từ ảnh");
        changes.MapGet("/{id:guid}/Identity", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GetIdentityCheckQuery(id), ct)).ToOk(http))
            .Produces<IdentityCheckViewDto>()
            .WithSummary("Xác thực CCCD của đề nghị: dữ liệu QR, chỗ khác với hồ sơ (số CCCD che khi không có HR.Employee.Identity)");
        foreach (var (side, back) in new[] { ("Front", false), ("Back", true) })
            changes.MapGet($"/{{id:guid}}/Identity/{side}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                {
                    var result = await sender.Send(new GetIdentityCheckImageQuery(id, back), ct);
                    if (result.IsFailure) return ProblemFactory.ToResult(http, result.Error);
                    http.Response.Headers.CacheControl = "no-store";
                    return Results.Stream(result.Value.Content, result.Value.ContentType);
                })
                .WithSummary($"Ảnh mặt {(back ? "sau" : "trước")} CCCD (chính nhân viên, hoặc HR.Employee.Identity) – mỗi lần xem ghi nhật ký");

        var onboarding = api.MapResource("Onboarding_Task", "HR");
        onboarding.MapPost("/{id:guid}/Complete", (Guid id, CompleteOffboardingTaskRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new CompleteOnboardingTaskCommand(id, v, b.EvidenceDocumentId), ct))
            .WithSummary("Việc tiếp nhận xong kèm bằng chứng DOC (If-Match)");
        onboarding.MapPost("/{id:guid}/Waive", (Guid id, PersonnelReasonRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new WaiveOnboardingTaskCommand(id, v, b.Reason), ct))
            .WithSummary("Miễn việc tiếp nhận có lý do (If-Match)");

        var types = api.MapResource("Credential_Type", "CER");
        types.MapGet("/", async (ISender sender, HttpContext http, CancellationToken ct) => (await sender.Send(new ListCredentialTypesQuery(), ct)).ToOk(http))
            .WithSummary("FR-CER-001 · Danh mục loại bằng cấp/chứng chỉ");
        types.MapPost("/", async (SaveCredentialTypeRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
            (await sender.Send(new CreateCredentialTypeCommand(b.Code, b.Name, b.ExpiryRequired), ct)).ToCreated(http, x => $"{Prefix}/Credential_Type/{x.Id}"));
        types.MapPatch("/{id:guid}", (Guid id, SaveCredentialTypeRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
            sender.SendVersionedAsync(http, v => new UpdateCredentialTypeCommand(id, v, b.Name, b.ExpiryRequired, b.Active ?? true), ct));

        var credentials = api.MapResource("Employee_Credential", "CER");
        credentials.MapGet("/", async ([FromQuery(Name = "Employee_ID")] Guid? employeeId, [FromQuery(Name = "Status")] EmployeeCredentialVerificationStatus? status,
                [FromQuery(Name = "Expired_Only")] bool? expiredOnly, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListCredentialsQuery(employeeId, status, expiredOnly == true), ct)).ToOk(http))
            .WithSummary("API-CER-01 · Hồ sơ bằng cấp trong phạm vi quyền");
        credentials.MapPost("/", async (CreateCredentialRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CreateCredentialCommand(b.EmployeeId, b.CredentialTypeId, b.Number, b.Issuer, b.ValidFrom, b.ValidTo, b.NoExpiry,
                    b.DocumentId), ct)).ToCreated(http, x => $"{Prefix}/Employee_Credential/{x.Credential.Id}"))
            .WithSummary("API-CER-02 · Lập hồ sơ nháp (trống Employee_ID = của chính mình)");
        credentials.MapGet("/Report", async ([FromQuery(Name = "On")] DateOnly? on, [FromQuery(Name = "Department_ID")] Guid? departmentId,
                [FromQuery(Name = "Format")] string? format, ISender sender, IOrganizationModuleApi organization, HttpContext http, CancellationToken ct) =>
            {
                if (!ReportFiles.TryParse(format, out var file)) return ReportFiles.Invalid(http);
                var result = await sender.Send(new GetCompetencyMatrixQuery(on, departmentId), ct);
                if (file is not { } f || result.IsFailure) return (IResult)result.ToOk(http);
                var document = await CompetencyMatrixDocument.BuildAsync(result.Value, departmentId, organization, ct);
                return ReportFiles.File(http, f, () => CompetencyMatrixDocument.Csv(document.Sections[^1]), () => document,
                    $"ma-tran-dap-ung-{result.Value.On:yyyyMMdd}");
            })
            .Produces<CompetencyMatrixDto>()
            .WithSummary("API-CER-06 · Ma trận đáp ứng tại ngày (kiêm nhiệm tính riêng); Format=json|csv|xlsx|pdf");
        credentials.MapGet("/Expiring", async ([FromQuery(Name = "Days")] int? days, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListExpiringCredentialsQuery(days ?? 60), ct)).ToOk(http))
            .WithSummary("UI-CER-03 · Hồ sơ sắp hết hạn kèm khóa học mở cùng loại");
        credentials.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GetCredentialQuery(id), ct)).ToOkWithETag(http))
            .WithSummary("API-CER-03 · Chi tiết, lịch sử xác minh, liên kết gia hạn");
        credentials.MapPatch("/{id:guid}", (Guid id, UpdateCredentialRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new UpdateCredentialCommand(id, v, b.Number, b.Issuer, b.ValidFrom, b.ValidTo, b.NoExpiry, b.DocumentId), ct))
            .WithSummary("API-CER-04 · Sửa hồ sơ nháp (If-Match)");
        credentials.MapPost("/{id:guid}/Submit", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new SubmitCredentialCommand(id, v), ct))
            .WithSummary("API-CER-05 · Nộp xác minh (If-Match)");
        credentials.MapPost("/{id:guid}/Verify", (Guid id, VerifyCredentialRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new VerifyCredentialCommand(id, v, b.Conclusion, b.Basis), ct))
            .WithSummary("FR-CER-003 · Kết luận xác minh có căn cứ (không tự xác minh) (If-Match)");
        credentials.MapPost("/{id:guid}/Renew", async (Guid id, RenewCredentialRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new RenewCredentialCommand(id, b.Number, b.Issuer, b.ValidFrom, b.ValidTo, b.NoExpiry, b.DocumentId), ct))
                .ToCreated(http, x => $"{Prefix}/Employee_Credential/{x.Credential.Id}"))
            .WithSummary("FR-CER-005 · Gia hạn = hồ sơ mới liên kết kỳ trước");

        var requirements = api.MapResource("Position_Requirement", "CER");
        requirements.MapGet("/", async ([FromQuery(Name = "Position_ID")] Guid positionId, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListRequirementVersionsQuery(positionId), ct)).ToOk(http))
            .WithSummary("UI-CER-02 · Các phiên bản yêu cầu của vị trí");
        requirements.MapPost("/", async (CreateRequirementVersionRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
            {
                var result = await sender.Send(new CreateRequirementVersionCommand(b.PositionId, b.CredentialTypeIds, b.EffectiveFrom), ct);
                return result.IsSuccess
                    ? (IResult)TypedResults.Created($"{Prefix}/Position_Requirement?Position_ID={result.Value.PositionId}", result.Value)
                    : ProblemFactory.ToResult(http, result.Error);
            })
            .WithSummary("FR-CER-004 · Phiên bản yêu cầu mới (kết thúc phiên bản trước)");
    }
}

/// <summary>Tác vụ Worker HR: áp quyết định nghỉ việc tới ngày hiệu lực, hết hạn hợp đồng (SQ02).</summary>
internal sealed class PersonnelLifecycleJob(IOrganizationModuleApi organization, IServiceScopeFactory scopes, IOptions<PersonnelOptions> options,
    ILogger<PersonnelLifecycleJob> logger) : IScheduledJob
{
    public string Name => "HR.PersonnelLifecycle";

    public TimeSpan Interval => TimeSpan.FromMinutes(Math.Max(1, options.Value.LifecycleIntervalMinutes));

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        await scopes.ForEachCompanyAsync(await organization.GetActiveCompanyIdsAsync(cancellationToken), Name, logger, async (scope, companyId) =>
        {
            var changed = await scope.ServiceProvider.GetRequiredService<PersonnelLifecycleService>().RunAsync(cancellationToken);
            // FR-HR-002: quyết định kết luận thử việc tới ngày hiệu lực → Passed/Failed.
            changed += await scope.ServiceProvider.GetRequiredService<ProbationService>().ApplyConclusionsAsync(cancellationToken);
            if (changed > 0) logger.LogInformation("HR công ty {CompanyId}: {Count} thay đổi theo ngày hiệu lực.", companyId, changed);
        }, cancellationToken);
    }
}

/// <summary>Tác vụ Worker CER: nhắc hạn chứng chỉ (FR-CER-005).</summary>
internal sealed class CredentialReminderJob(IOrganizationModuleApi organization, IServiceScopeFactory scopes, IOptions<CredentialReminderOptions> options,
    ILogger<CredentialReminderJob> logger) : IScheduledJob
{
    public string Name => "CER.CredentialReminder";

    public TimeSpan Interval => TimeSpan.FromMinutes(Math.Max(1, options.Value.IntervalMinutes));

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        if (!options.Value.Enabled) return;
        await scopes.ForEachCompanyAsync(await organization.GetActiveCompanyIdsAsync(cancellationToken), Name, logger, async (scope, companyId) =>
        {
            var created = await scope.ServiceProvider.GetRequiredService<CredentialReminderService>().RunAsync(cancellationToken);
            if (created > 0) logger.LogInformation("Đã tạo {Count} thông báo nhắc hạn chứng chỉ cho công ty {CompanyId}.", created, companyId);
        }, cancellationToken);
    }
}

/// <summary>Tác vụ Worker HR: nhắc hạn kết thúc thử việc (FR-HR-002 – chốt 2026-11-13).</summary>
internal sealed class ProbationReminderJob(IOrganizationModuleApi organization, IServiceScopeFactory scopes, IOptions<ProbationReminderOptions> options,
    ILogger<ProbationReminderJob> logger) : IScheduledJob
{
    public string Name => "HR.ProbationReminder";

    public TimeSpan Interval => TimeSpan.FromMinutes(Math.Max(1, options.Value.IntervalMinutes));

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        if (!options.Value.Enabled) return;
        await scopes.ForEachCompanyAsync(await organization.GetActiveCompanyIdsAsync(cancellationToken), Name, logger, async (scope, companyId) =>
        {
            var created = await scope.ServiceProvider.GetRequiredService<ProbationService>().RemindAsync(cancellationToken);
            if (created > 0) logger.LogInformation("Đã tạo {Count} thông báo nhắc hạn thử việc cho công ty {CompanyId}.", created, companyId);
        }, cancellationToken);
    }
}
