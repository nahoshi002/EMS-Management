using System.Globalization;
using System.Text.Json;
using Ems.BuildingBlocks.Application.Banking;
using Ems.SharedKernel.Banking;
using Ems.SharedKernel.Localization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Ems.BuildingBlocks.Infrastructure.Banking;

/// <summary>
/// Chọn bộ kết nối theo cấu hình từng ngân hàng (Banking:&lt;mã&gt;:Mode/Provider/BaseUrl/ClientId/ClientSecret/DebitAccount/TimeoutSeconds – sửa trên màn
/// Cấu hình hệ thống, khóa bí mật mã hóa trong CSDL). Lỗi mạng/quá thời gian khi gửi lệnh → Unknown (không tự gửi lại); khi hỏi trạng thái/tra tên → Unavailable.
/// Chế độ Giả lập bị từ chối khi máy chủ chạy Production (G10).
/// </summary>
public sealed class BankGateway(IConfiguration configuration, IEnumerable<IBankConnector> connectors, IHostEnvironment environment,
    ILogger<BankGateway> logger) : IBankGateway
{
    public BankConnectionSettings Settings(string bankCode)
    {
        var section = configuration.GetSection($"Banking:{bankCode}");
        var mode = Enum.TryParse<BankConnectionMode>(section["Mode"], true, out var m) ? m : BankConnectionMode.Off;
        var timeout = int.TryParse(section["TimeoutSeconds"], NumberStyles.Integer, CultureInfo.InvariantCulture, out var t) ? Math.Clamp(t, 5, 300) : 30;
        return new BankConnectionSettings(bankCode, mode, Blank(section["Provider"]), Blank(section["BaseUrl"]), Blank(section["ClientId"]),
            Blank(section["ClientSecret"]), Blank(section["DebitAccount"]), timeout);
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>Bộ kết nối dùng được cho ngân hàng, hoặc lý do không dùng được.</summary>
    private (IBankConnector? Connector, BankConnectionSettings Settings, string? Problem) Resolve(string bankCode)
    {
        var settings = Settings(bankCode);
        if (BankCatalog.Find(bankCode) is null) return (null, settings, Texts.T("Ngân hàng không có trong danh mục EMS."));
        switch (settings.Mode)
        {
            case BankConnectionMode.Off:
                return (null, settings, Texts.T("Chưa bật kết nối API cho ngân hàng này (Cấu hình hệ thống → Ngân hàng)."));
            case BankConnectionMode.Simulator when environment.IsProduction():
                return (null, settings, Texts.T("Chế độ Giả lập không được dùng trên máy chủ Production."));
            case BankConnectionMode.Aggregator when settings.Provider is null:
                return (null, settings, Texts.T("Chưa chọn nhà cung cấp trung gian (Provider)."));
        }
        var key = settings.Mode switch
        {
            BankConnectionMode.Direct => bankCode,
            BankConnectionMode.Aggregator => settings.Provider!,
            _ => SimulatorBankConnector.SimulatorKey,
        };
        var connector = connectors.FirstOrDefault(c => c.Kind == settings.Mode && c.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
        return connector is null
            ? (null, settings, settings.Mode == BankConnectionMode.Direct
                ? Texts.T("Chưa có bộ kết nối API trực tiếp cho ngân hàng này (cần hợp đồng, tài liệu và môi trường thử của ngân hàng).")
                : Texts.F("Chưa có bộ kết nối cho nhà cung cấp trung gian \"{0}\".", settings.Provider!))
            : (connector, settings, null);
    }

    public BankConnectionStatus Status(string bankCode)
    {
        var (connector, settings, problem) = Resolve(bankCode);
        return new BankConnectionStatus(bankCode, settings.Mode.ToString(), settings.Provider, connector?.CanInquireName == true, connector?.CanSubmit == true,
            problem);
    }

    public async Task<BankNameInquiry> InquireNameAsync(string bankCode, string accountNumber, CancellationToken cancellationToken = default)
    {
        var (connector, settings, problem) = Resolve(bankCode);
        if (connector is not { CanInquireName: true }) return new BankNameInquiry(BankInquiryOutcome.NotConfigured, Message: problem);
        using var timeout = Timeout(settings, cancellationToken);
        try
        {
            return await connector.InquireNameAsync(settings, accountNumber, timeout.Token);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Tra tên tài khoản tại {Bank} lỗi.", bankCode);
            return new BankNameInquiry(BankInquiryOutcome.Unavailable, Message: Texts.F("Không tra được tên chủ tài khoản: {0}", ex.Message));
        }
    }

    public async Task<BankSubmitResult> SubmitAsync(BankPaymentOrder order, CancellationToken cancellationToken = default)
    {
        var (connector, settings, problem) = Resolve(order.BankCode);
        if (connector is not { CanSubmit: true }) return new BankSubmitResult(BankSubmitOutcome.NotSent, Message: problem ?? Texts.T("Bộ kết nối không hỗ trợ gửi lệnh chi."));
        using var timeout = Timeout(settings, cancellationToken);
        try
        {
            return await connector.SubmitAsync(settings, order, timeout.Token);
        }
        catch (Exception ex)
        {
            // Đã có thể tới ngân hàng: không biết kết quả → chờ đối soát, không tự gửi lại (cùng nguyên tắc email Unknown).
            logger.LogWarning(ex, "Gửi lệnh chi {Reference} tới {Bank} không rõ kết quả.", order.ClientReference, order.BankCode);
            return new BankSubmitResult(BankSubmitOutcome.Unknown, Message: Texts.F("Mất phản hồi khi gửi lệnh: {0}", ex.Message));
        }
    }

    public async Task<BankStatusResult> GetStatusAsync(string bankCode, string clientReference, CancellationToken cancellationToken = default)
    {
        var (connector, settings, problem) = Resolve(bankCode);
        if (connector is null) return new BankStatusResult(BankOrderState.Unavailable, Message: problem);
        using var timeout = Timeout(settings, cancellationToken);
        try
        {
            return await connector.GetStatusAsync(settings, clientReference, timeout.Token);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Hỏi trạng thái lệnh {Reference} tại {Bank} lỗi.", clientReference, bankCode);
            return new BankStatusResult(BankOrderState.Unavailable, Message: Texts.F("Không hỏi được trạng thái lệnh: {0}", ex.Message));
        }
    }

    private static CancellationTokenSource Timeout(BankConnectionSettings settings, CancellationToken cancellationToken)
    {
        var source = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        source.CancelAfter(TimeSpan.FromSeconds(settings.TimeoutSeconds));
        return source;
    }
}

/// <summary>
/// Ngân hàng GIẢ LẬP để chạy thử quy trình khi chưa có API thật (không chuyển tiền). Lệnh lưu vào tệp JSON trong thư mục tạm của máy (API và Worker cùng máy
/// dùng chung). Quy ước: tra tên số TK tận cùng 0000 → không có tài khoản; dòng có số TK tận cùng 9999 → lỗi; còn lại chi thành công khi đối soát.
/// </summary>
public sealed class SimulatorBankConnector(TimeProvider clock) : IBankConnector
{
    public const string SimulatorKey = "Simulator";
    private static readonly SemaphoreSlim Lock = new(1, 1);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record StoredOrder(string Reference, string BankReference, DateTimeOffset At, List<BankPaymentLine> Lines);

    public BankConnectionMode Kind => BankConnectionMode.Simulator;

    public string Key => SimulatorKey;

    public bool CanInquireName => true;

    public bool CanSubmit => true;

    internal static string StorePath => Path.Combine(Path.GetTempPath(), "ems-bank-simulator", "orders.json");

    public Task<BankNameInquiry> InquireNameAsync(BankConnectionSettings settings, string accountNumber, CancellationToken cancellationToken) =>
        Task.FromResult(accountNumber.EndsWith("0000", StringComparison.Ordinal)
            ? new BankNameInquiry(BankInquiryOutcome.NotFound, Message: Texts.T("Giả lập: không có tài khoản."))
            : new BankNameInquiry(BankInquiryOutcome.Found, null, Texts.T("Giả lập: tài khoản có tồn tại, không trả tên chủ tài khoản.")));

    public async Task<BankSubmitResult> SubmitAsync(BankConnectionSettings settings, BankPaymentOrder order, CancellationToken cancellationToken)
    {
        await Lock.WaitAsync(cancellationToken);
        try
        {
            var orders = await ReadAsync(cancellationToken);
            if (orders.FirstOrDefault(o => o.Reference == order.ClientReference) is { } existing) // chống nhận trùng theo mã tham chiếu
                return new BankSubmitResult(BankSubmitOutcome.Accepted, existing.BankReference, Texts.T("Giả lập: lệnh đã có (nhận trùng)."));
            var stored = new StoredOrder(order.ClientReference, "SIM-" + Guid.NewGuid().ToString("N")[..10].ToUpperInvariant(), clock.GetUtcNow(), [.. order.Lines]);
            orders.Add(stored);
            await WriteAsync(orders, cancellationToken);
            return new BankSubmitResult(BankSubmitOutcome.Accepted, stored.BankReference, Texts.T("Giả lập: đã nhận lệnh, chờ duyệt trên cổng ngân hàng."));
        }
        finally
        {
            Lock.Release();
        }
    }

    public async Task<BankStatusResult> GetStatusAsync(BankConnectionSettings settings, string clientReference, CancellationToken cancellationToken)
    {
        await Lock.WaitAsync(cancellationToken);
        try
        {
            var order = (await ReadAsync(cancellationToken)).FirstOrDefault(o => o.Reference == clientReference);
            if (order is null) return new BankStatusResult(BankOrderState.NotFound, Message: Texts.T("Giả lập: ngân hàng không có lệnh này."));
            var lines = order.Lines.Select(l => l.AccountNumber.EndsWith("9999", StringComparison.Ordinal)
                ? new BankLineResult(l.LineReference, false, null, Texts.T("Giả lập: tài khoản nhận không hợp lệ."))
                : new BankLineResult(l.LineReference, true, $"{order.BankReference}-{l.LineReference[..8]}")).ToList();
            return new BankStatusResult(BankOrderState.Completed, order.BankReference, Texts.T("Giả lập: đã duyệt và chi."), lines);
        }
        finally
        {
            Lock.Release();
        }
    }

    private static async Task<List<StoredOrder>> ReadAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(StorePath)) return [];
        await using var stream = File.OpenRead(StorePath);
        return await JsonSerializer.DeserializeAsync<List<StoredOrder>>(stream, Json, cancellationToken) ?? [];
    }

    private static async Task WriteAsync(List<StoredOrder> orders, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(StorePath)!);
        await using var stream = File.Create(StorePath);
        await JsonSerializer.SerializeAsync(stream, orders, Json, cancellationToken);
    }
}
