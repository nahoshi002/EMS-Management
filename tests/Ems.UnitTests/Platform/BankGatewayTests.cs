using Ems.BuildingBlocks.Application.Banking;
using Ems.BuildingBlocks.Infrastructure.Banking;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace Ems.UnitTests.Platform;

/// <summary>
/// Bộ chọn kết nối ngân hàng thật (bước 7 – 2026-12-06): theo cấu hình Banking:&lt;mã&gt;:Mode; Giả lập bị chặn trên Production (G10); lỗi khi gửi lệnh → Unknown
/// (không tự gửi lại – G5), lỗi khi hỏi trạng thái/tra tên → Unavailable; bộ giả lập nhận trùng theo mã tham chiếu và trả kết quả từng dòng.
/// </summary>
public sealed class BankGatewayTests
{
    private sealed class Env(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "Ems.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }

    /// <summary>Bộ kết nối API trực tiếp giả: ném lỗi mạng khi được yêu cầu.</summary>
    private sealed class ThrowingConnector(string key) : IBankConnector
    {
        public BankConnectionMode Kind => BankConnectionMode.Direct;
        public string Key => key;
        public bool CanInquireName => true;
        public bool CanSubmit => true;
        public BankConnectionSettings? Seen { get; private set; }

        public Task<BankNameInquiry> InquireNameAsync(BankConnectionSettings settings, string accountNumber, CancellationToken cancellationToken) =>
            throw new HttpRequestException("connection reset");

        public Task<BankSubmitResult> SubmitAsync(BankConnectionSettings settings, BankPaymentOrder order, CancellationToken cancellationToken)
        {
            Seen = settings;
            throw new TaskCanceledException("timeout");
        }

        public Task<BankStatusResult> GetStatusAsync(BankConnectionSettings settings, string clientReference, CancellationToken cancellationToken) =>
            throw new HttpRequestException("503");
    }

    private static BankGateway Gateway(Dictionary<string, string?> settings, string environment = "Development", params IBankConnector[] connectors) =>
        new(new ConfigurationBuilder().AddInMemoryCollection(settings).Build(),
            connectors.Length > 0 ? connectors : [new SimulatorBankConnector(TimeProvider.System)], new Env(environment), NullLogger<BankGateway>.Instance);

    private static BankPaymentOrder Order(string reference, params string[] accounts) => new("VCB", reference, "Chi luong",
        accounts.Select((a, i) => new BankPaymentLine($"{i:D8}{Guid.NewGuid():N}", a, "NGUYEN VAN A", 1_000_000, "LUONG")).ToList());

    [Fact]
    public async Task Off_and_unknown_bank_are_not_connected_and_nothing_is_sent()
    {
        var gateway = Gateway([]);
        var status = gateway.Status("VCB");
        Assert.Equal(("Off", false), (status.Mode, status.CanSubmit));
        Assert.Contains("Chưa bật kết nối", status.Problem);
        Assert.Equal(BankSubmitOutcome.NotSent, (await gateway.SubmitAsync(Order("R0", "1234567890"))).Outcome);
        Assert.Equal(BankInquiryOutcome.NotConfigured, (await gateway.InquireNameAsync("VCB", "1234567890")).Outcome);
        Assert.Contains("không có trong danh mục", Gateway(new() { ["Banking:XYZ:Mode"] = "Simulator" }).Status("XYZ").Problem);
    }

    [Fact]
    public async Task G10_simulator_is_refused_on_production()
    {
        var gateway = Gateway(new() { ["Banking:VCB:Mode"] = "Simulator" }, "Production");
        Assert.Equal("Chế độ Giả lập không được dùng trên máy chủ Production.", gateway.Status("VCB").Problem);
        Assert.Equal(BankSubmitOutcome.NotSent, (await gateway.SubmitAsync(Order("R1", "1234567890"))).Outcome);
        Assert.True(Gateway(new() { ["Banking:VCB:Mode"] = "Simulator" }, "Staging").Status("VCB").CanSubmit);
    }

    [Fact]
    public void Direct_or_aggregator_without_adapter_explains_what_is_missing()
    {
        var gateway = Gateway(new() { ["Banking:VCB:Mode"] = "Direct", ["Banking:BIDV:Mode"] = "Aggregator", ["Banking:CTG:Mode"] = "Aggregator",
            ["Banking:CTG:Provider"] = "TrungGianA" });
        Assert.Contains("Chưa có bộ kết nối API trực tiếp", gateway.Status("VCB").Problem);
        Assert.Contains("Chưa chọn nhà cung cấp trung gian", gateway.Status("BIDV").Problem);
        Assert.Contains("\"TrungGianA\"", gateway.Status("CTG").Problem);
    }

    [Fact]
    public async Task G5_network_error_when_sending_is_unknown_and_when_checking_is_unavailable()
    {
        var connector = new ThrowingConnector("VCB");
        var gateway = Gateway(new()
        {
            ["Banking:VCB:Mode"] = "Direct", ["Banking:VCB:ClientSecret"] = "khoa-thu", ["Banking:VCB:DebitAccount"] = "999", ["Banking:VCB:TimeoutSeconds"] = "1",
        }, "Production", connector);
        Assert.True(gateway.Status("VCB").CanSubmit);
        var sent = await gateway.SubmitAsync(Order("R2", "1234567890"));
        Assert.Equal(BankSubmitOutcome.Unknown, sent.Outcome);
        Assert.Equal(("khoa-thu", "999", 5), (connector.Seen!.ClientSecret, connector.Seen.DebitAccount, connector.Seen.TimeoutSeconds)); // tối thiểu 5 giây
        Assert.Equal(BankOrderState.Unavailable, (await gateway.GetStatusAsync("VCB", "R2")).State);
        Assert.Equal(BankInquiryOutcome.Unavailable, (await gateway.InquireNameAsync("VCB", "1234567890")).Outcome);
    }

    [Fact]
    public async Task Simulator_accepts_once_per_reference_and_reports_line_results()
    {
        var gateway = Gateway(new() { ["Banking:VCB:Mode"] = "Simulator" });
        var reference = "TEST" + Guid.NewGuid().ToString("N")[..12];
        Assert.Equal(BankOrderState.NotFound, (await gateway.GetStatusAsync("VCB", reference)).State);
        var order = Order(reference, "1234567890", "5555559999");
        var first = await gateway.SubmitAsync(order);
        var again = await gateway.SubmitAsync(order);
        Assert.Equal((BankSubmitOutcome.Accepted, first.BankReference), (again.Outcome, again.BankReference)); // nhận trùng → cùng lệnh
        var status = await gateway.GetStatusAsync("VCB", reference);
        Assert.Equal(BankOrderState.Completed, status.State);
        Assert.Equal([true, false], status.Lines!.OrderBy(l => l.LineReference).Select(l => l.Paid));
        Assert.Equal(BankInquiryOutcome.NotFound, (await gateway.InquireNameAsync("VCB", "1234560000")).Outcome);
        Assert.Equal((BankInquiryOutcome.Found, null), ((await gateway.InquireNameAsync("VCB", "1234567890")).Outcome,
            (await gateway.InquireNameAsync("VCB", "1234567890")).HolderName));
    }
}
