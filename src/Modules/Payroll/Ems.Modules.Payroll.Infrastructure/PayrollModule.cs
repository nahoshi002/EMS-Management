using Ems.BuildingBlocks.Infrastructure.DataCorrection;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Infrastructure;
using Ems.BuildingBlocks.Infrastructure.Persistence;
using Ems.BuildingBlocks.Web.Http;
using Ems.BuildingBlocks.Web.Modules;
using Ems.Modules.Payroll.Application;
using Ems.Modules.Payroll.Application.Periods;
using Ems.Modules.Payroll.Application.Policies;
using Ems.Modules.Payroll.Contracts;
using Ems.Modules.Payroll.Domain;
using Ems.Modules.Payroll.Infrastructure.Persistence;
using Ems.Modules.Platform.Contracts;
using Ems.SharedKernel.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.Modules.Payroll.Infrastructure;

/// <summary>PAY · Tiền lương. Endpoint theo danh mục API-PAY (sổ 06) và các tài nguyên đi kèm.</summary>
public sealed class PayrollModule : IModule
{
    private const string Prefix = ModuleExtensions.ApiPrefix;

    public string Code => "PAY";

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddEmsDbContext<PayrollDbContext>(configuration, PayrollDbContext.SchemaName);
        services.AddDataCorrection<PayrollDbContext>(); // công cụ quản trị dữ liệu (ADR-0009)
        services.AddScoped<IPayrollDbContext>(sp => sp.GetRequiredService<PayrollDbContext>());
        services.AddPayrollApplication();
        // Bước 7 (2026-12-06): Worker gửi lệnh chi qua Outbox và đối soát định kỳ với ngân hàng.
        services.AddScoped<Ems.BuildingBlocks.Infrastructure.Outbox.IOutboxMessageHandler, BankTransferOrderPreparedHandler>();
        services.AddScoped<Ems.BuildingBlocks.Infrastructure.Jobs.IScheduledJob, BankTransferStatusJob>();
        // Chốt C5 (2026-12-12): lô chi lương → đề nghị chi nháp FIN qua Outbox.
        services.AddScoped<Ems.BuildingBlocks.Infrastructure.Outbox.IOutboxMessageHandler, PaymentBatchRequestedHandler>();
        services.AddScoped<Ems.BuildingBlocks.Infrastructure.Outbox.IOutboxMessageHandler, PaymentBatchCancelledHandler>();
    }

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        var policies = api.MapResource("Salary_Policy", "PAY");
        policies.MapGet("/", async ([FromQuery(Name = "Code")] string? code, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListSalaryPoliciesQuery(code), ct)).ToOk(http))
            .WithSummary("FR-PAY-001 · Chính sách thu nhập và các phiên bản");
        policies.MapPost("/", async (SaveSalaryPolicyRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CreateSalaryPolicyCommand(b.Code, b.EffectiveFrom, JsonBody.RawText(b.FormulaDefinition)), ct))
                .ToCreated(http, p => $"{Prefix}/Salary_Policy"))
            .WithSummary("FR-PAY-002 · Tạo chính sách / phiên bản mới (nháp) – công thức JSON khai báo");
        policies.MapPatch("/{id:guid}", (Guid id, SaveSalaryPolicyRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new UpdateSalaryPolicyCommand(id, v, b.EffectiveFrom, JsonBody.RawText(b.FormulaDefinition)), ct))
            .WithSummary("Sửa chính sách nháp (If-Match) – phải chạy thử lại");
        policies.MapPost("/{id:guid}/Test", (Guid id, TestSalaryPolicyRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new TestSalaryPolicyCommand(id, v, (b.Cases ?? []).Select(c => new PolicyTestCase(c.PositionCode, c.PresentDays,
                    c.PaidLeaveDays, c.UnpaidLeaveDays, c.ApprovedOvertimeMinutes, c.Items)).ToList()), ct))
            .WithSummary("FR-PAY-002 · Chạy thử trên dữ liệu kiểm thử (If-Match); đạt → Tested");
        policies.MapPost("/{id:guid}/Submit", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                Accepted(http, await sender.Send(new SubmitSalaryPolicyCommand(id), ct)))
            .WithSummary("Trình kích hoạt chính sách qua SYS (202)");

        var periods = api.MapResource("Payroll_Period", "PAY");
        periods.MapGet("/", async ([AsParameters] PeriodListParameters p, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListPayrollPeriodsQuery(p.ToPageRequest(), p.Status, p.Search, p.InProgress == true), ct)).ToOk(http))
            .WithSummary("API-PAY-01 · Danh sách kỳ lương");
        periods.MapPost("/", async (CreatePayrollPeriodRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CreatePayrollPeriodCommand(b.Code, b.AttendancePeriodCode, b.SalaryPolicyCode), ct))
                .ToCreated(http, p => $"{Prefix}/Payroll_Period/{p.Id}"))
            .WithSummary("API-PAY-02 · Tạo kỳ lương nháp từ kỳ công đã khóa và chính sách Active");
        periods.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GetPayrollPeriodQuery(id), ct)).ToOkWithETag(http))
            .WithSummary("API-PAY-03 · Chi tiết kỳ lương");
        periods.MapPatch("/{id:guid}", (Guid id, UpdatePayrollPeriodRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new UpdatePayrollPeriodCommand(id, v, b.SalaryPolicyCode), ct))
            .WithSummary("API-PAY-04 · Đổi chính sách kỳ nháp (If-Match)");
        periods.MapPost("/{id:guid}/Submit", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                Accepted(http, await sender.Send(new SubmitPayrollPeriodCommand(id), ct)))
            .WithSummary("API-PAY-05 · Trình duyệt bảng lương (202) – người lập không tự duyệt cuối");
        periods.MapGet("/Report", async ([FromQuery(Name = "Payroll_Period_ID")] Guid periodId, [FromQuery(Name = "Format")] string? format,
                    ISender sender, HttpContext http, CancellationToken ct) =>
            {
                if (!ReportFiles.TryParse(format, out var file)) return ReportFiles.Invalid(http);
                // Mọi định dạng tệp (csv/xlsx/pdf) đi cùng cờ xuất như CSV trước đây (ghi Audit_Log xuất).
                var result = await sender.Send(new GetPayrollReportQuery(periodId, file is not null), ct);
                if (result.IsFailure) return ProblemFactory.ToResult(http, result.Error);
                return file switch
                {
                    null => Results.Ok(result.Value),
                    Ems.BuildingBlocks.Application.Exports.ExportFormat.Csv =>
                        Results.File(PayrollReportCsv.Write(result.Value), "text/csv; charset=utf-8", $"quy-luong-{result.Value.Code}.csv"),
                    _ => ReportFiles.File(http, file.Value, () => PayrollReportCsv.Write(result.Value), () => PayrollReportDocument.Build(result.Value),
                        $"quy-luong-{result.Value.Code}"),
                };
            })
            .WithSummary("API-PAY-06 · Quỹ lương theo đơn vị (FR-PAY-008) (Format=csv|xlsx|pdf)");
        periods.MapPost("/{id:guid}/Close", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new ClosePayrollPeriodCommand(id, v), ct))
            .WithSummary("API-PAY-07 · Khóa kỳ khi đã chi đủ (200/409, If-Match)");
        periods.MapPost("/{id:guid}/Cancel", (Guid id, CancelPayrollPeriodRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new CancelPayrollPeriodCommand(id, v, b.Reason), ct))
            .WithSummary("Hủy bảng lương nháp (lý do, If-Match) – kỳ công được dùng cho bảng lương mới (rà soát A3)");
        periods.MapPost("/{id:guid}/Items", async (Guid id, SetPayrollItemsRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new SetPayrollItemsCommand(id, b.Items?.Select(i => new PayrollItemInput(i.EmployeeId, i.Code, i.Amount, i.Note)).ToList()!), ct))
                .ToOk(http))
            .WithSummary("FR-PAY-003 · Khoản phát sinh của kỳ (thay toàn bộ khoản của nhân viên trong danh sách)");
        periods.MapPost("/{id:guid}/Calculate", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CalculatePayrollPeriodCommand(id), ct)).ToOk(http))
            .WithSummary("FR-PAY-003 · Tính lương (lưu đầu vào, phiên bản công và công thức từng người)");
        periods.MapGet("/{id:guid}/Lines", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListPayrollLinesQuery(id), ct)).ToOk(http))
            .WithSummary("Dòng lương trong phạm vi quyền");
        periods.MapGet("/{id:guid}/Review", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ReviewPayrollPeriodQuery(id), ct)).ToOk(http))
            .WithSummary("FR-PAY-004 · Chênh lệch so kỳ trước và bất thường");
        periods.MapGet("/{id:guid}/Adjustments", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListPayrollAdjustmentsQuery(id), ct)).ToOk(http))
            .WithSummary("Điều chỉnh của các dòng thuộc kỳ (kỳ gốc)");
        periods.MapGet("/{id:guid}/Payment_Batches", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListPaymentBatchesQuery(id), ct)).ToOk(http))
            .WithSummary("Lô chi của kỳ");
        periods.MapPost("/{id:guid}/Payment_Batches", async (Guid id, CreatePaymentBatchRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CreatePaymentBatchCommand(id, b.Number), ct)).ToCreated(http, x => $"{Prefix}/Payroll_Period/{id}/Payment_Batches"))
            .WithSummary("FR-PAY-007 · Lập lô đề nghị chi");

        var adjustments = api.MapResource("Payroll_Adjustment", "PAY");
        adjustments.MapPost("/", async (CreatePayrollAdjustmentRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CreatePayrollAdjustmentCommand(b.PayrollLineId, b.Amount, b.Reason), ct)).ToCreated(http, a => $"{Prefix}/Payroll_Adjustment/{a.Id}"))
            .WithSummary("FR-PAY-005 · Điều chỉnh truy lĩnh/khấu trừ cho dòng kỳ đã duyệt");
        adjustments.MapPost("/{id:guid}/Submit", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                Accepted(http, await sender.Send(new SubmitPayrollAdjustmentCommand(id), ct)))
            .WithSummary("Trình duyệt điều chỉnh qua SYS (202) – duyệt xong được tính vào kỳ lương kế tiếp");

        var batches = api.MapResource("Payment_Batch", "PAY");
        batches.MapGet("/{id:guid}/List", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
            {
                var result = await sender.Send(new ExportPaymentBatchQuery(id), ct);
                return result.IsSuccess ? Results.File(result.Value, "text/csv; charset=utf-8", "danh-sach-chi.csv") : ProblemFactory.ToResult(http, result.Error);
            })
            .WithSummary("FR-PAY-007 · Danh sách chi (CSV)");
        batches.MapGet("/{id:guid}/Lines", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListPaymentBatchLinesQuery(id), ct)).ToOk(http))
            .WithSummary("Dòng chi của lô: số tiền chi ở lô này và kết quả từng người (rà soát A1)");
        batches.MapPost("/{id:guid}/Reconcile", (Guid id, ReconcilePaymentBatchRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new ReconcilePaymentBatchCommand(id, v, b.UnpaidEmployeeIds ?? [], b.Note), ct))
            .WithSummary("FR-PAY-007 · Ghi kết quả chi: đủ hoặc một phần (người chưa nhận) (If-Match)");
        // Bước 7 (2026-12-06): tệp chi lương theo mẫu ngân hàng; lệnh chi qua API ngân hàng (chờ duyệt trên cổng ngân hàng) và đối soát.
        batches.MapPost("/{id:guid}/Bank_File", async (Guid id, ExportBankFileRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ExportBankFileCommand(id, b.TemplateId), ct)).ToOk(http))
            .WithSummary("Xuất tệp chi lương theo mẫu ngân hàng (PAY.BankFile.Export) – người thiếu tài khoản/khác ngân hàng liệt kê riêng, không vào tệp");
        batches.MapGet("/{id:guid}/Bank_Files", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListPaymentBatchFilesQuery(id), ct)).ToOk(http))
            .WithSummary("Các tệp chi lương đã xuất của lô (SHA-256, số dòng, tổng tiền)");
        batches.MapPost("/{id:guid}/Bank_Transfer", async (Guid id, SendBankTransferRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new SendBankTransferCommand(id, b.BankCode), ct)).ToOk(http))
            .WithSummary("Gửi lệnh chi qua API ngân hàng (PAY.BankTransfer.Send; người gửi khác người lập lô) – ngân hàng nhận ở trạng thái chờ duyệt OTP/token");
        batches.MapGet("/{id:guid}/Bank_Transfers", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListBankTransferOrdersQuery(id), ct)).ToOk(http))
            .WithSummary("Lệnh chi qua ngân hàng của lô và kết quả từng dòng (số TK che)");
        batches.MapPost("/{id:guid}/Reconcile_From_Bank", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new ReconcileBatchFromBankCommand(id, v), ct))
            .WithSummary("Ghi kết quả lô theo kết quả ngân hàng: đủ hoặc một phần (If-Match)");
        var orders = api.MapResource("Bank_Transfer_Order", "PAY");
        orders.MapPost("/{id:guid}/Check", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CheckBankTransferOrderCommand(id), ct)).ToOk(http))
            .WithSummary("Đối soát: hỏi ngân hàng trạng thái lệnh (không gửi lại lệnh)");
        var bankFiles = api.MapResource("Payment_Batch_File", "PAY");
        bankFiles.MapGet("/{id:guid}/Content", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
            {
                var result = await sender.Send(new GetPaymentBatchFileQuery(id), ct);
                return result.IsSuccess ? Results.File(result.Value.Content, result.Value.ContentType, result.Value.Name) : ProblemFactory.ToResult(http, result.Error);
            })
            .WithSummary("Tải tệp chi lương đã xuất (ghi nhật ký)");
        var templates = api.MapResource("Bank_File_Template", "PAY");
        templates.MapGet("/", async (ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListBankFileTemplatesQuery(), ct)).ToOk(http))
            .WithSummary("Mẫu tệp chi lương của các ngân hàng");
        templates.MapPost("/", async (SaveBankFileTemplateRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CreateBankFileTemplateCommand(b), ct)).ToCreated(http, x => $"{Prefix}/Bank_File_Template/{x.Id}"))
            .WithSummary("Thêm mẫu tệp chi lương (PAY.BankFile.Manage)");
        templates.MapPut("/{id:guid}", (Guid id, SaveBankFileTemplateRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new UpdateBankFileTemplateCommand(id, v, b), ct))
            .WithSummary("Sửa mẫu tệp chi lương (If-Match; bản cũ → 409)");
        templates.MapPost("/Defaults", async (ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new CreateDefaultBankFileTemplatesCommand(), ct)).ToOk(http))
            .WithSummary("Tạo mẫu khởi tạo cho ngân hàng chưa có mẫu (KHÔNG phải mẫu chính thức – đối chiếu cổng ngân hàng trước khi dùng)");
        batches.MapPost("/{id:guid}/Cancel", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new CancelPaymentBatchCommand(id, v), ct))
            .WithSummary("Hủy lô chưa có kết quả (If-Match)");

        api.MapResource("Payslip", "PAY").MapGet("/Mine", async (ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GetMyPayslipsQuery(), ct)).ToOk(http))
            .WithSummary("FR-PAY-006 · Phiếu lương của tôi (kỳ đã duyệt; ghi Audit_Log)");
    }

    private static Microsoft.AspNetCore.Http.HttpResults.Results<Microsoft.AspNetCore.Http.HttpResults.Accepted<WorkflowInstanceDto>, Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult> Accepted(HttpContext http, Result<WorkflowInstanceDto> result) =>
        result.ToAccepted(http, x => $"{ModuleExtensions.ApiPrefix}/Workflow_Instance/{x.Id}");
}

internal sealed class PeriodListParameters : PageQueryParameters
{
    [FromQuery(Name = "Status")] public PayrollPeriodStatus? Status { get; set; }
    [FromQuery(Name = "In_Progress")] public bool? InProgress { get; set; }
}
