using System.Text.Json;
using Ems.BuildingBlocks.Application.Integration;
using Ems.BuildingBlocks.Application.Paging;
using Ems.Modules.Platform.Application.Integration;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.Platform.Domain;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.UnitTests.Platform;

/// <summary>BR-INT-01, NFR-INT-001 với một hệ thống giả "MCC" (NV-05 chưa chốt hệ thống thật).</summary>
public sealed class IntegrationTests : IDisposable
{
    /// <summary>Bộ xử lý giả ghi lại số lần tạo giao dịch nội bộ; có thể cấu hình để lỗi.</summary>
    private sealed class FakeAttendanceHandler : IIntegrationInboundHandler
    {
        public int Transactions { get; private set; }
        public bool Fail { get; set; }
        public bool Throw { get; set; }

        public string SystemCode => "MCC";

        public Task<Result> HandleAsync(string externalEventId, string messageType, JsonElement payload, CancellationToken cancellationToken = default)
        {
            if (Throw) throw new InvalidOperationException("Mất kết nối CSDL");
            if (Fail) return Task.FromResult(Result.Failure(Error.BusinessRule("TIME_DEVICE_UNKNOWN", "Máy chấm công chưa đăng ký.")));
            Transactions++;
            return Task.FromResult(Result.Success());
        }
    }

    private readonly FakeAttendanceHandler _handler = new();
    private readonly TestApp _app;

    public IntegrationTests() => _app = new TestApp(configure: s => s.AddSingleton<IIntegrationInboundHandler>(_handler));

    private static JsonElement Payload(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private Task<Result<IntegrationReceiptDto>> Receive(string eventId, string json = """{ "employee": "NV01", "at": "2026-11-10T07:58:00+07:00" }""") =>
        _app.Send(new ReceiveIntegrationMessageCommand("MCC", eventId, "Punch", Payload(json)));

    private Task<IntegrationMessage> Message(string eventId) => _app.Sys(db => db.IntegrationMessages.SingleAsync(m => m.ExternalEventId == eventId));

    [Fact]
    public async Task BR_INT_01_resending_same_event_does_not_create_second_internal_transaction()
    {
        var first = await Receive("EV-1");
        var again = await Receive("EV-1");

        Assert.False(first.Value.Duplicate);
        Assert.True(again.Value.Duplicate);
        Assert.Equal("Processed", again.Value.Message.Status);
        Assert.Equal(1, _handler.Transactions);
        Assert.Equal(1, await _app.Sys(db => db.IntegrationMessages.CountAsync()));
    }

    [Fact]
    public async Task Unknown_system_is_rejected_without_recording()
    {
        var result = await _app.Send(new ReceiveIntegrationMessageCommand("BANK", "EV-1", "Payment", Payload("{}")));
        Assert.Equal("INTEGRATION_SYSTEM_NOT_SUPPORTED", result.Error.Code);
        Assert.Equal(0, await _app.Sys(db => db.IntegrationMessages.CountAsync()));
    }

    [Fact]
    public async Task BR_INT_01_failure_goes_to_reconciliation_before_reload()
    {
        _handler.Fail = true;
        var failed = await Receive("EV-2");
        Assert.Equal("TIME_DEVICE_UNKNOWN", failed.Error.Code);
        Assert.Equal(IntegrationMessageStatus.Needs_Reconciliation, (await Message("EV-2")).Status);

        // Nguồn gửi lại khi chưa đối soát: không xử lý.
        _handler.Fail = false;
        Assert.Equal("INTEGRATION_EVENT_NEEDS_RECONCILIATION", (await Receive("EV-2")).Error.Code);
        Assert.Equal(0, _handler.Transactions);

        // Danh sách cần xử lý (NFR-INT-001).
        var pending = (await _app.Send(new ListIntegrationMessagesQuery(new PageRequest(), IntegrationMessageStatus.Needs_Reconciliation, null, null, null))).Value;
        var item = Assert.Single(pending.Items);

        var allowed = await _app.Send(new ReconcileIntegrationMessageCommand(item.Id, Convert.FromBase64String(item.RowVersion), true, "Đã đăng ký máy chấm công"));
        Assert.Equal("Retry_Allowed", allowed.Value.Status);

        var retried = await Receive("EV-2");
        Assert.Equal("Processed", retried.Value.Message.Status);
        Assert.Equal(1, retried.Value.Message.RetryCount);
        Assert.Equal(1, _handler.Transactions);
        var audit = await _app.Sys(db => db.AuditLogs.Where(a => a.ResourceId == item.Id && a.Action == "Reconcile_Allow_Retry").Select(a => a.BeforeAfter).SingleAsync());
        Assert.Contains("Đã đăng ký máy chấm công", audit);
    }

    [Fact]
    public async Task Handler_exception_is_captured_as_reconciliation()
    {
        _handler.Throw = true;
        var result = await Receive("EV-3");
        Assert.Equal("INTEGRATION_HANDLER_FAILED", result.Error.Code);
        Assert.Equal(IntegrationMessageStatus.Needs_Reconciliation, (await Message("EV-3")).Status);
    }

    [Fact]
    public async Task BR_INT_01_same_event_id_with_different_content_is_flagged_not_processed()
    {
        _handler.Fail = true;
        await Receive("EV-4", """{ "employee": "NV01" }""");
        _handler.Fail = false;
        var item = await Message("EV-4");
        await _app.Send(new ReconcileIntegrationMessageCommand(item.Id, item.RowVersion, true, "Cho nạp lại"));

        var conflict = await Receive("EV-4", """{ "employee": "NV02" }""");
        Assert.Equal("INTEGRATION_EVENT_CONFLICT", conflict.Error.Code);
        Assert.Equal(IntegrationMessageStatus.Needs_Reconciliation, (await Message("EV-4")).Status);
        Assert.Equal(0, _handler.Transactions);
    }

    [Fact]
    public async Task Processed_event_with_different_content_keeps_status_and_is_audited()
    {
        await Receive("EV-5", """{ "employee": "NV01" }""");
        var conflict = await Receive("EV-5", """{ "employee": "NV09" }""");

        Assert.Equal("INTEGRATION_EVENT_CONFLICT", conflict.Error.Code);
        var message = await Message("EV-5");
        Assert.Equal(IntegrationMessageStatus.Processed, message.Status); // giao dịch nội bộ đã có, không cho nạp lại
        Assert.Equal(1, await _app.Sys(db => db.AuditLogs.CountAsync(a => a.ResourceId == message.Id && a.Action == "Payload_Conflict")));
    }

    [Fact]
    public async Task Resolved_event_is_closed_for_good()
    {
        _handler.Fail = true;
        await Receive("EV-6");
        var item = await Message("EV-6");
        await _app.Send(new ReconcileIntegrationMessageCommand(item.Id, item.RowVersion, false, "Đã nhập tay"));
        _handler.Fail = false;

        Assert.Equal("INTEGRATION_EVENT_CLOSED", (await Receive("EV-6")).Error.Code);
        Assert.Equal(0, _handler.Transactions);
    }

    [Fact]
    public async Task Outbound_ledger_unknown_result_is_not_resent_until_reconciled()
    {
        var ticket = await _app.WithScope(sp => sp.GetRequiredService<IIntegrationLedger>().BeginOutboundAsync("KETOAN", "CT-001", new string('a', 64)));
        Assert.False(ticket.Value.AlreadyProcessed);
        await _app.WithScope(sp => sp.GetRequiredService<IIntegrationLedger>().CompleteOutboundAsync(ticket.Value.MessageId, OutboundOutcome.Unknown, "timeout"));

        var resend = await _app.WithScope(sp => sp.GetRequiredService<IIntegrationLedger>().BeginOutboundAsync("KETOAN", "CT-001", new string('a', 64)));
        Assert.Equal("INTEGRATION_EVENT_NEEDS_RECONCILIATION", resend.Error.Code);

        var message = await Message("CT-001");
        Assert.Equal(IntegrationMessageDirection.Outbound, message.Direction);
        await _app.Send(new ReconcileIntegrationMessageCommand(message.Id, message.RowVersion, true, "Bên kế toán chưa nhận"));
        var retry = await _app.WithScope(sp => sp.GetRequiredService<IIntegrationLedger>().BeginOutboundAsync("KETOAN", "CT-001", new string('a', 64)));
        await _app.WithScope(sp => sp.GetRequiredService<IIntegrationLedger>().CompleteOutboundAsync(retry.Value.MessageId, OutboundOutcome.Succeeded, null));

        var afterSuccess = await _app.WithScope(sp => sp.GetRequiredService<IIntegrationLedger>().BeginOutboundAsync("KETOAN", "CT-001", new string('a', 64)));
        Assert.True(afterSuccess.Value.AlreadyProcessed); // FR-FIN-007: đồng bộ lại không tạo chứng từ thứ hai
    }

    public void Dispose() => _app.Dispose();
}
