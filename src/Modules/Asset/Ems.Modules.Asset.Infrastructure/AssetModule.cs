using Ems.BuildingBlocks.Infrastructure.DataCorrection;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Web.Security;
using Ems.BuildingBlocks.Infrastructure;
using Ems.BuildingBlocks.Web.Http;
using Ems.BuildingBlocks.Web.Modules;
using Ems.Modules.Asset.Application;
using Ems.Modules.Asset.Application.Assets;
using Ems.Modules.Asset.Application.Certificates;
using Ems.Modules.Asset.Application.Eligibility;
using Ems.Modules.Asset.Application.Reports;
using Ems.Modules.Asset.Contracts;
using Ems.Modules.Asset.Domain;
using Ems.Modules.Asset.Infrastructure.Persistence;
using Ems.SharedKernel.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.Modules.Asset.Infrastructure;

/// <summary>AST · Tài sản trang thiết bị và EQC · Kiểm định hiệu chuẩn (schema Asset, GĐ 2). Endpoint theo danh mục API-AST, API-EQC (sổ 06).</summary>
public sealed class AssetModule : IModule
{
    private const string Prefix = ModuleExtensions.ApiPrefix;

    public string Code => "AST";

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddEmsDbContext<AssetDbContext>(configuration, AssetDbContext.SchemaName);
        services.AddDataCorrection<AssetDbContext>(); // công cụ quản trị dữ liệu (ADR-0009)
        services.AddScoped<IAssetDbContext>(sp => sp.GetRequiredService<AssetDbContext>());
        services.AddAssetApplication();
        services.AddOptions<CertificateReminderOptions>().Bind(configuration.GetSection(CertificateReminderOptions.SectionName));
        // FR-EQC-011: chỉ Worker chạy tác vụ định kỳ (ScheduledJobRunner); API chỉ đăng ký, không chạy.
        services.AddScoped<Ems.BuildingBlocks.Infrastructure.Jobs.IScheduledJob, CertificateReminderJob>();
        // Outbox (Worker): C8 hồ sơ thiết bị từ phiếu nhận PUR, C10 báo người đặt lịch, C11 báo EQM hồ sơ xử lý giấy bị từ chối.
        services.AddScoped<Ems.BuildingBlocks.Infrastructure.Outbox.IOutboxMessageHandler, GoodsReceiptEquipmentReceivedHandler>();
        services.AddScoped<Ems.BuildingBlocks.Infrastructure.Outbox.IOutboxMessageHandler, EquipmentBookingsAffectedHandler>();
        services.AddScoped<Ems.BuildingBlocks.Infrastructure.Outbox.IOutboxMessageHandler, RecertificationRequestedHandler>();
    }

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        MapEquipmentTypes(api);
        MapEquipment(api);
        MapOperations(api);
        MapBookings(api);
        MapRequirements(api);
        MapCertificates(api);
    }

    private static void MapEquipmentTypes(IEndpointRouteBuilder api)
    {
        var types = api.MapResource("Equipment_Type", "AST");

        types.MapGet("/", async ([AsParameters] EquipmentTypeListParameters p, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListEquipmentTypesQuery(p.ToPageRequest(), p.Search, p.Status), ct)).ToOk(http))
            .WithSummary("Danh mục nhóm thiết bị");

        types.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GetEquipmentTypeQuery(id), ct)).ToOkWithETag(http))
            .WithSummary("Chi tiết nhóm thiết bị");

        types.MapPost("/", async (SaveEquipmentTypeRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CreateEquipmentTypeCommand(body.Code, body.Name), ct))
                .ToCreated(http, t => $"{Prefix}/Equipment_Type/{t.Id}"))
            .WithSummary("Tạo nhóm thiết bị");

        types.MapPatch("/{id:guid}", (Guid id, SaveEquipmentTypeRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new UpdateEquipmentTypeCommand(id, v, body.Code, body.Name), ct))
            .WithSummary("Sửa nhóm thiết bị (If-Match)");

        types.MapPost("/{id:guid}/Status", async (Guid id, ChangeStatusRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                AssetHttp.TryEnum<EquipmentTypePolicyStatus>(body.Status, "status", out var status, out var error)
                    ? await sender.SendVersionedAsync(http, v => new ChangeEquipmentTypeStatusCommand(id, v, status), ct)
                    : ProblemFactory.ToProblem(http, error))
            .RequirePermissionOf<ChangeEquipmentTypeStatusCommand>() // 403 trước kiểm định dạng/tệp (rà soát bảo mật)
            .WithSummary("Ngừng/dùng lại nhóm thiết bị (Active, Inactive) – không xóa (If-Match)");
    }

    private static void MapEquipment(IEndpointRouteBuilder api)
    {
        var equipment = api.MapResource("Equipment", "AST");

        equipment.MapGet("/", async ([AsParameters] EquipmentListParameters p, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListEquipmentQuery(p.ToPageRequest(), p.Search, p.TypeId, p.LifecycleStatus, p.TechnicalStatus, p.DepartmentId, p.NotOperational == true), ct))
                .ToOk(http))
            .WithSummary("API-AST-01 · Danh sách thiết bị trong phạm vi quyền");

        equipment.MapPost("/", async (SaveEquipmentRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CreateEquipmentCommand(body.TypeId, body.Code, body.Name, body.Model, body.SerialNumber, body.ItemId), ct))
                .ToCreated(http, e => $"{Prefix}/Equipment/{e.Id}"))
            .WithSummary("API-AST-02 · Tạo hồ sơ thiết bị nháp (FR-AST-001: mã duy nhất, sê-ri trùng bị chặn)");

        equipment.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GetEquipmentQuery(id), ct)).ToOkWithETag(http))
            .WithSummary("API-AST-03 · Chi tiết thiết bị");

        equipment.MapPatch("/{id:guid}", (Guid id, SaveEquipmentRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new UpdateEquipmentCommand(id, v, body.TypeId, body.Code, body.Name, body.Model,
                    body.SerialNumber, body.ItemId), ct))
            .WithSummary("API-AST-04 · Cập nhật (If-Match); mã và nhóm chỉ đổi khi còn nháp");

        equipment.MapPost("/{id:guid}/Submit", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                AssetHttp.Accepted(http, await sender.Send(new SubmitEquipmentCommand(id), ct)))
            .WithSummary("API-AST-05 · Trình phát hành hồ sơ (202); duyệt xong thiết bị Active");

        equipment.MapPost("/{id:guid}/Submit_Disposal", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                AssetHttp.Accepted(http, await sender.Send(new SubmitEquipmentDisposalCommand(id), ct)))
            .WithSummary("FR-AST-006 · Trình thanh lý (202); duyệt xong thiết bị Disposed, hồ sơ cũ vẫn tra cứu");

        equipment.MapPost("/{id:guid}/Technical_Status", async (Guid id, ChangeStatusRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                AssetHttp.TryEnum<EquipmentTechnicalStatus>(body.Status, "status", out var status, out var error)
                    ? await sender.SendVersionedAsync(http, v => new ChangeTechnicalStatusCommand(id, v, status), ct)
                    : ProblemFactory.ToProblem(http, error))
            .RequirePermissionOf<ChangeTechnicalStatusCommand>() // 403 trước kiểm định dạng/tệp (rà soát bảo mật)
            .WithSummary("CL07 · Đổi tình trạng kỹ thuật (Operational, Faulty, Under_Maintenance) – khôi phục bị chặn khi còn báo hỏng (If-Match)");

        equipment.MapGet("/Report", async ([FromQuery(Name = "From")] DateOnly? from, [FromQuery(Name = "To")] DateOnly? to,
                    [FromQuery(Name = "Due_Before")] DateOnly? dueBefore, [FromQuery(Name = "Department_ID")] Guid? departmentId,
                    [FromQuery(Name = "Format")] string? format, [FromQuery(Name = "Section")] string? section,
                    ISender sender, HttpContext http, CancellationToken ct) =>
            {
                if (!ReportFiles.TryParse(format, out var file)) return ReportFiles.Invalid(http);
                // Mọi định dạng tệp (csv/xlsx/pdf) đi cùng cờ xuất như CSV trước đây (ghi nhật ký xuất).
                var result = await sender.Send(new GetEquipmentReportQuery(from, to, dueBefore, departmentId, file is not null), ct);
                if (result.IsFailure) return ProblemFactory.ToResult(http, result.Error);
                return file switch
                {
                    null => Results.Ok(result.Value),
                    Ems.BuildingBlocks.Application.Exports.ExportFormat.Csv => Results.File(AssetReportCsv.Write(result.Value, section), "text/csv; charset=utf-8",
                        $"bao-cao-thiet-bi-{(section ?? "Statuses").ToLowerInvariant()}-{result.Value.From:yyyyMMdd}.csv"),
                    _ => ReportFiles.File(http, file.Value, () => AssetReportCsv.Write(result.Value, section),
                        () => AssetReportDocument.Build(result.Value, departmentId is not null), $"bao-cao-thiet-bi-{result.Value.From:yyyyMMdd}"),
                };
            })
            .Produces<EquipmentReportDto>()
            .WithSummary("API-AST-06 · Báo cáo thiết bị: theo đơn vị và trạng thái, bảo trì sắp/quá hạn, chi phí (Format=csv|xlsx|pdf, Section=Statuses|Due|Costs cho csv)");

        equipment.MapGet("/{id:guid}/Assignments", async (Guid id, [FromQuery(Name = "At")] DateTimeOffset? at, ISender sender, HttpContext http,
                    CancellationToken ct) => (await sender.Send(new ListEquipmentAssignmentsQuery(id, at), ct)).ToOk(http))
            .WithSummary("FR-AST-002 · Lịch sử bàn giao; At = người giữ tại thời điểm");

        equipment.MapPost("/{id:guid}/Assignments", async (Guid id, CreateEquipmentAssignmentRequest body, ISender sender, HttpContext http,
                    CancellationToken ct) =>
                (await sender.Send(new CreateEquipmentAssignmentCommand(id, body.EmployeeId, body.DepartmentId, body.StartAt, body.EndAt), ct))
                .ToCreated(http, a => $"{Prefix}/Equipment/{id}/Assignments"))
            .WithSummary("FR-AST-002/003 · Lập biên bản bàn giao, điều chuyển, cho mượn (chờ người nhận xác nhận)");

        equipment.MapGet("/{id:guid}/Maintenance_Requests", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListMaintenanceRequestsQuery(id), ct)).ToOk(http))
            .WithSummary("FR-AST-004/005 · Yêu cầu bảo trì, sửa chữa của thiết bị");

        equipment.MapPost("/{id:guid}/Maintenance_Requests", async (Guid id, CreateMaintenanceRequestRequest body, ISender sender, HttpContext http,
                    CancellationToken ct) =>
            {
                if (!AssetHttp.TryEnum<MaintenanceRequestType>(body.Type, "type", out var type, out var error)) return ProblemFactory.ToResult(http, error);
                return (await sender.Send(new CreateMaintenanceRequestCommand(id, type, body.DueDate), ct))
                    .ToCreated(http, r => $"{Prefix}/Equipment/{id}/Maintenance_Requests");
            })
            .RequirePermissionOf<CreateMaintenanceRequestCommand>() // 403 trước kiểm định dạng/tệp (rà soát bảo mật)
            .WithSummary("FR-AST-004/005 · Báo hỏng (Breakdown – thiết bị dừng ngay) hoặc lập bảo trì phòng ngừa (Preventive)");

        equipment.MapGet("/{id:guid}/Bookings", async (Guid id, [FromQuery(Name = "From")] DateTimeOffset? from,
                    [FromQuery(Name = "To")] DateTimeOffset? to, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListEquipmentBookingsQuery(id, from, to), ct)).ToOk(http))
            .WithSummary("Lịch sử dụng của thiết bị");

        equipment.MapPost("/{id:guid}/Evaluate_Eligibility", async (Guid id, EvaluateEligibilityRequest body, ISender sender, HttpContext http,
                    CancellationToken ct) => (await sender.Send(new EvaluateEligibilityCommand(id, body.UseFrom, body.UseTo), ct)).ToOk(http))
            .WithSummary("API-EQC-07 · Đánh giá điều kiện tại khoảng [UseFrom, UseTo): Eligible / Not_Eligible / Undetermined kèm lý do");

        equipment.MapGet("/{id:guid}/Eligibility_Logs", async (Guid id, [AsParameters] PageQueryParameters p, ISender sender, HttpContext http,
                    CancellationToken ct) => (await sender.Send(new ListEligibilityLogsQuery(id, p.ToPageRequest()), ct)).ToOk(http))
            .WithSummary("BR-EQC-06 · Nhật ký đánh giá (căn cứ và lý do)");
    }

    private static void MapOperations(IEndpointRouteBuilder api)
    {
        var assignments = api.MapResource("Equipment_Assignment", "AST");

        assignments.MapPost("/{id:guid}/Accept", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new AcceptEquipmentAssignmentCommand(id, v), ct))
            .WithSummary("FR-AST-002 · Người nhận xác nhận bàn giao (If-Match)");

        assignments.MapPost("/{id:guid}/Return", (Guid id, ReturnEquipmentAssignmentRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new ReturnEquipmentAssignmentCommand(id, v, body.EndAt), ct))
            .WithSummary("FR-AST-002 · Thu hồi (EndAt trống = bây giờ) (If-Match)");

        assignments.MapPost("/{id:guid}/Cancel", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new CancelEquipmentAssignmentCommand(id, v), ct))
            .WithSummary("Hủy biên bản chưa được xác nhận (If-Match)");

        var requests = api.MapResource("Maintenance_Request", "AST");

        requests.MapGet("/", async ([AsParameters] MaintenanceListParameters p, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListAllMaintenanceRequestsQuery(p.ToPageRequest(), p.Search, p.Status, p.Type, p.OpenOnly ?? false, p.Overdue ?? false), ct)).ToOk(http))
            .WithSummary("FR-AST-004/005 · Phiếu bảo trì trên thiết bị xem được – Open_Only (đang mở, thiết bị hoạt động), Overdue, Status, Type, Search mã/tên thiết bị");

        requests.MapPost("/{id:guid}/Start", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new StartMaintenanceRequestCommand(id, v), ct))
            .WithSummary("Bắt đầu thực hiện – thiết bị Under_Maintenance (If-Match)");

        requests.MapPost("/{id:guid}/Complete", (Guid id, CompleteMaintenanceRequestRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new CompleteMaintenanceRequestCommand(id, v, body.Result, body.Cost, body.Restored), ct))
            .WithSummary("FR-AST-004/005 · Hoàn thành có kết quả; Restored = xác nhận khôi phục (If-Match)");

        requests.MapPost("/{id:guid}/Cancel", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new CancelMaintenanceRequestCommand(id, v), ct))
            .WithSummary("Hủy yêu cầu chưa thực hiện – không phải xác nhận khôi phục (If-Match)");
    }

    private static void MapBookings(IEndpointRouteBuilder api)
    {
        var bookings = api.MapResource("Equipment_Booking", "AST");

        bookings.MapGet("/Mine", async (ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListMyEquipmentBookingsQuery(), ct)).ToOk(http))
            .WithSummary("Lịch đặt thiết bị của tôi: chưa kết thúc và đã kết thúc trong 7 ngày (app di động)");

        bookings.MapPost("/", async (CreateEquipmentBookingRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
            {
                var result = await sender.Send(new CreateEquipmentBookingCommand(body.EquipmentId, body.StartAt, body.EndAt), ct);
                if (result.IsFailure) return ProblemFactory.ToResult(http, result.Error);
                if (result.Value.Booking is not { } booking) return AssetHttp.NotEligible(http, result.Value.Eligibility);
                http.Response.Headers.ETag = ETag.Format(booking.RowVersion);
                return TypedResults.Created($"{Prefix}/Equipment/{booking.EquipmentId}/Bookings", result.Value);
            })
            .WithSummary("API-AST-07 · Đặt lịch sau kiểm tra hiệu lực (201); chưa đủ điều kiện → 409 kèm lý do, không lưu lịch");

        bookings.MapPost("/{id:guid}/Start", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
            {
                var version = ETag.ReadIfMatch(http.Request);
                if (version.IsFailure) return ProblemFactory.ToResult(http, version.Error);
                var result = await sender.Send(new StartEquipmentBookingCommand(id, version.Value), ct);
                if (result.IsFailure) return ProblemFactory.ToResult(http, result.Error);
                if (result.Value.Booking is not { } booking) return AssetHttp.NotEligible(http, result.Value.Eligibility);
                http.Response.Headers.ETag = ETag.Format(booking.RowVersion);
                return TypedResults.Ok(result.Value);
            })
            .WithSummary("API-AST-08 · Kiểm tra lại trước khi bắt đầu (200/409); bị chặn thì lịch giữ Booked (If-Match)");

        bookings.MapPost("/{id:guid}/Complete", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new CompleteEquipmentBookingCommand(id, v), ct))
            .WithSummary("Kết thúc sử dụng (If-Match)");

        bookings.MapPost("/{id:guid}/Cancel", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new CancelEquipmentBookingCommand(id, v), ct))
            .WithSummary("Hủy lịch chưa bắt đầu (If-Match)");
    }

    private static void MapRequirements(IEndpointRouteBuilder api)
    {
        var requirements = api.MapResource("Equipment_Requirement", "EQC");

        requirements.MapGet("/", async ([FromQuery(Name = "Equipment_Type_ID")] Guid? typeId, [FromQuery(Name = "Equipment_ID")] Guid? equipmentId,
                    [FromQuery(Name = "Kind")] EquipmentRequirementKind? kind, [FromQuery(Name = "Effective_On")] DateOnly? on,
                    ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListEquipmentRequirementsQuery(typeId, equipmentId, kind, on), ct)).ToOk(http))
            .WithSummary("FR-EQC-001 · Yêu cầu giấy theo nhóm/thiết bị và phiên bản");

        requirements.MapPost("/", async (CreateEquipmentRequirementRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
            {
                if (!AssetHttp.TryEnum<EquipmentRequirementKind>(body.Kind, "kind", out var kind, out var error)) return ProblemFactory.ToResult(http, error);
                return (await sender.Send(new CreateEquipmentRequirementCommand(body.EquipmentTypeId, body.EquipmentId, kind, body.Scope, body.IsRequired,
                        body.ExpiryRequired, body.EffectiveFrom, body.EffectiveTo, body.Basis), ct))
                    .ToCreated(http, r => $"{Prefix}/Equipment_Requirement");
            })
            .RequirePermissionOf<CreateEquipmentRequirementCommand>() // 403 trước kiểm định dạng/tệp (rà soát bảo mật)
            .WithSummary("BR-EQC-01 · Thêm phiên bản yêu cầu (đóng phiên bản trước); miễn giấy cần quyền riêng");

        requirements.MapPost("/{id:guid}/End", (Guid id, EndEquipmentRequirementRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new EndEquipmentRequirementCommand(id, v, body.EffectiveTo), ct))
            .WithSummary("Kết thúc áp dụng phiên bản yêu cầu (If-Match)");
    }

    private static void MapCertificates(IEndpointRouteBuilder api)
    {
        var certificates = api.MapResource("Equipment_Certificate", "EQC");

        certificates.MapGet("/", async ([AsParameters] CertificateListParameters p, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListEquipmentCertificatesQuery(p.ToPageRequest(), p.Search, p.EquipmentId, p.Kind, p.LifecycleStatus,
                    p.VerificationStatus, p.Expiry), ct)).ToOk(http))
            .WithSummary("API-EQC-01 · Danh sách giấy kiểm định/hiệu chuẩn trong phạm vi quyền");

        certificates.MapPost("/", async (SaveEquipmentCertificateRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
            {
                if (!AssetHttp.TryContent(body, out var content, out var error)) return ProblemFactory.ToResult(http, error);
                return (await sender.Send(new CreateEquipmentCertificateCommand(body.EquipmentId, body.PreviousCertificateId, content), ct))
                    .ToCreated(http, c => $"{Prefix}/Equipment_Certificate/{c.Id}");
            })
            .RequirePermissionOf<CreateEquipmentCertificateCommand>() // 403 trước kiểm định dạng/tệp (rà soát bảo mật)
            .WithSummary("API-EQC-02 · Tạo hồ sơ kỳ mới (nháp); gia hạn = hồ sơ mới liên kết kỳ trước (FR-EQC-007)");

        certificates.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GetEquipmentCertificateQuery(id), ct)).ToOkWithETag(http))
            .WithSummary("API-EQC-03 · Chi tiết giấy kèm phạm vi và tệp bằng chứng");

        certificates.MapPatch("/{id:guid}", async (Guid id, SaveEquipmentCertificateRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
            {
                if (!AssetHttp.TryContent(body, out var content, out var error)) return ProblemFactory.ToResult(http, error);
                return await sender.SendVersionedAsync(http, v => new UpdateEquipmentCertificateCommand(id, v, body.PreviousCertificateId, content), ct);
            })
            .RequirePermissionOf<UpdateEquipmentCertificateCommand>() // 403 trước kiểm định dạng/tệp (rà soát bảo mật)
            .WithSummary("API-EQC-04 · Sửa nháp (If-Match); Equipment_ID không đổi; kết luận xác minh bị xóa");

        certificates.MapPost("/{id:guid}/Submit", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                AssetHttp.Accepted(http, await sender.Send(new SubmitEquipmentCertificateCommand(id), ct)))
            .WithSummary("API-EQC-05 · Trình phê duyệt nội bộ (202) – cần Verified + Accepted và thời hạn đủ thông tin");

        certificates.MapGet("/Report", async ([FromQuery(Name = "From")] DateOnly? from, [FromQuery(Name = "To")] DateOnly? to,
                    [FromQuery(Name = "Kind")] EquipmentCertificateKind? kind, [FromQuery(Name = "Format")] string? format,
                    [FromQuery(Name = "Section")] string? section, ISender sender, HttpContext http, CancellationToken ct) =>
            {
                if (!ReportFiles.TryParse(format, out var file)) return ReportFiles.Invalid(http);
                var result = await sender.Send(new GetCertificateReportQuery(from, to, kind, file is not null), ct);
                if (result.IsFailure) return ProblemFactory.ToResult(http, result.Error);
                return file switch
                {
                    null => Results.Ok(result.Value),
                    Ems.BuildingBlocks.Application.Exports.ExportFormat.Csv => Results.File(AssetReportCsv.Write(result.Value, section), "text/csv; charset=utf-8",
                        $"bao-cao-giay-thiet-bi-{(section ?? "Expiring").ToLowerInvariant()}-{result.Value.From:yyyyMMdd}.csv"),
                    _ => ReportFiles.File(http, file.Value, () => AssetReportCsv.Write(result.Value, section),
                        () => AssetReportDocument.Build(result.Value, kind?.ToString()), $"bao-cao-giay-thiet-bi-{result.Value.From:yyyyMMdd}"),
                };
            })
            .WithSummary("API-EQC-06 · Báo cáo giấy: sắp hết hạn (đã có kỳ sau?), theo trạng thái, thiết bị chưa cấu hình (Format=csv|xlsx|pdf, Section=Expiring|Statuses|Unconfigured cho csv)");

        certificates.MapPost("/{id:guid}/Verify", async (Guid id, VerifyEquipmentCertificateRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                AssetHttp.TryEnum<EquipmentCertificateVerificationStatus>(body.VerificationStatus, "verificationStatus", out var status, out var error)
                && AssetHttp.TryEnum<EquipmentCertificateAcceptanceResult>(body.AcceptanceResult, "acceptanceResult", out var acceptance, out error)
                    ? await sender.SendVersionedAsync(http, v => new VerifyEquipmentCertificateCommand(id, v, status, acceptance, body.Note), ct)
                    : ProblemFactory.ToProblem(http, error))
            .RequirePermissionOf<VerifyEquipmentCertificateCommand>() // 403 trước kiểm định dạng/tệp (rà soát bảo mật)
            .WithSummary("API-EQC-08 · Xác minh và kết luận kỹ thuật (Verified/Needs_Info/Rejected + Accepted/Not_Accepted) (If-Match)");

        certificates.MapPost("/{id:guid}/Revoke", (Guid id, RevokeEquipmentCertificateRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new RevokeEquipmentCertificateCommand(id, v, body.Reason), ct))
            .WithSummary("API-EQC-09 · Thu hồi có lý do – lần kiểm tra kế tiếp phản ánh ngay; báo người đã đặt lịch (If-Match)");

        certificates.MapPost("/{id:guid}/Cancel", (Guid id, CancelEquipmentCertificateRequest? body, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new CancelEquipmentCertificateCommand(id, v, body?.Reason), ct))
            .WithSummary("B8 · Hủy giấy nháp đã bị từ chối/không chấp nhận (If-Match) – giữ hồ sơ, không là căn cứ đánh giá");

        certificates.MapPost("/{id:guid}/Scopes", async (Guid id, SaveCertificateScopeRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new AddCertificateScopeCommand(id, body.Parameter, body.Range, body.Unit, body.Assessment), ct))
                .ToCreated(http, s => $"{Prefix}/Equipment_Certificate/{id}"))
            .WithSummary("FR-EQC-003 · Thêm phạm vi thông số (chỉ khi nháp)");

        certificates.MapPatch("/{id:guid}/Scopes/{scopeId:guid}", (Guid id, Guid scopeId, SaveCertificateScopeRequest body, ISender sender,
                    HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new UpdateCertificateScopeCommand(id, scopeId, v, body.Parameter, body.Range, body.Unit,
                    body.Assessment), ct))
            .WithSummary("FR-EQC-003 · Sửa phạm vi thông số (chỉ khi nháp, If-Match của dòng phạm vi)");

        certificates.MapPost("/{id:guid}/Documents", async (Guid id, AddCertificateDocumentRequest body, ISender sender, HttpContext http,
                    CancellationToken ct) =>
                (await sender.Send(new AddCertificateDocumentCommand(id, body.DocumentVersionId), ct))
                .ToCreatedImmutable(http, d => $"{Prefix}/Equipment_Certificate/{id}"))
            .WithSummary("SQ05 · Gắn phiên bản tệp bằng chứng (Document_Version của DOC, chỉ khi nháp)");
    }
}

/// <summary>Chuyển chuỗi trong thân yêu cầu sang enum, trả lỗi 400 theo trường; phản hồi 202/409 riêng của phân hệ.</summary>
internal static class AssetHttp
{
    public static bool TryEnum<T>(string? value, string field, out T result, out Error error) where T : struct, Enum
    {
        if (Enum.TryParse(value?.Trim(), ignoreCase: true, out result) && Enum.IsDefined(result))
        {
            error = Error.None;
            return true;
        }
        error = Error.Validation(field, Texts.F("Giá trị phải là một trong: {0}.", string.Join(", ", Enum.GetNames<T>())));
        return false;
    }

    public static bool TryContent(SaveEquipmentCertificateRequest body, out CertificateContent content, out Error error)
    {
        content = null!;
        if (!TryEnum<EquipmentCertificateKind>(body.Kind, "kind", out var kind, out error)) return false;
        if (!TryEnum<EquipmentCertificateTimeBasis>(body.TimeBasis, "timeBasis", out var basis, out error)) return false;
        content = new CertificateContent(kind, body.Number, body.Issuer, body.PerformedDate, body.IssuedDate, basis, body.ValidFrom, body.ValidTo,
            body.ValidFromAt, body.ValidUntilAt, body.NoExpiry);
        return true;
    }

    public static Microsoft.AspNetCore.Http.HttpResults.Results<Microsoft.AspNetCore.Http.HttpResults.Accepted<Ems.Modules.Platform.Contracts.WorkflowInstanceDto>, Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult> Accepted(HttpContext http, Result<Ems.Modules.Platform.Contracts.WorkflowInstanceDto> result) =>
        result.ToAccepted(http, x => $"{ModuleExtensions.ApiPrefix}/Workflow_Instance/{x.Id}");

    /// <summary>409 kèm kết quả đánh giá (lý do, giấy thiếu, khoảng không đáp ứng – FR-EQC-010) trong phần mở rộng <c>eligibility</c>.</summary>
    public static IResult NotEligible(HttpContext http, EligibilityResultDto eligibility)
    {
        var problem = ProblemFactory.Create(http, AssetErrors.NotEligible);
        problem.Extensions["eligibility"] = eligibility;
        return TypedResults.Problem(problem);
    }
}

internal sealed class MaintenanceListParameters : PageQueryParameters
{
    [FromQuery(Name = "Status")]
    public MaintenanceRequestStatus? Status { get; set; }

    [FromQuery(Name = "Type")]
    public MaintenanceRequestType? Type { get; set; }

    /// <summary>Đang mở (Open, In_Progress) trên thiết bị đang hoạt động – đúng điều kiện đếm của ô trang chủ AST.Maintenance_Open.</summary>
    [FromQuery(Name = "Open_Only")]
    public bool? OpenOnly { get; set; }

    /// <summary>Đang mở và quá ngày đến hạn.</summary>
    [FromQuery(Name = "Overdue")]
    public bool? Overdue { get; set; }
}

internal sealed class EquipmentTypeListParameters : PageQueryParameters
{
    [FromQuery(Name = "Status")]
    public EquipmentTypePolicyStatus? Status { get; set; }
}

internal sealed class EquipmentListParameters : PageQueryParameters
{
    [FromQuery(Name = "Type_ID")]
    public Guid? TypeId { get; set; }

    [FromQuery(Name = "Lifecycle_Status")]
    public EquipmentLifecycleStatus? LifecycleStatus { get; set; }

    [FromQuery(Name = "Technical_Status")]
    public EquipmentTechnicalStatus? TechnicalStatus { get; set; }

    [FromQuery(Name = "Department_ID")]
    public Guid? DepartmentId { get; set; }

    /// <summary>Đang dùng nhưng không ở tình trạng Operational – thẻ trang chủ.</summary>
    [FromQuery(Name = "Not_Operational")]
    public bool? NotOperational { get; set; }
}

internal sealed class CertificateListParameters : PageQueryParameters
{
    /// <summary>Expired | Expiring (30 ngày) – giấy mới nhất của từng thiết bị theo loại, như thẻ trang chủ.</summary>
    [FromQuery(Name = "Expiry")]
    public string? Expiry { get; set; }

    [FromQuery(Name = "Equipment_ID")]
    public Guid? EquipmentId { get; set; }

    [FromQuery(Name = "Kind")]
    public EquipmentCertificateKind? Kind { get; set; }

    [FromQuery(Name = "Lifecycle_Status")]
    public EquipmentCertificateLifecycleStatus? LifecycleStatus { get; set; }

    [FromQuery(Name = "Verification_Status")]
    public EquipmentCertificateVerificationStatus? VerificationStatus { get; set; }
}
