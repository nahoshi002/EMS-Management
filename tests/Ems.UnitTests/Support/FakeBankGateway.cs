using Ems.BuildingBlocks.Application.Banking;

namespace Ems.UnitTests.Support;

/// <summary>
/// Ngân hàng giả cho kiểm thử use case (bước 7 – 2026-12-06): mặc định mọi ngân hàng có kết nối, tra tên không trả tên, nhận lệnh, đối soát → chi đủ.
/// Test đổi từng hành vi qua thuộc tính; lệnh đã gửi lưu ở <see cref="Submitted"/>.
/// </summary>
public sealed class FakeBankGateway : IBankGateway
{
    public Func<string, BankConnectionStatus> StatusOf { get; set; } = code => new BankConnectionStatus(code, "Simulator", null, true, true, null);

    public Func<string, string, BankNameInquiry> Inquire { get; set; } = (_, _) => new BankNameInquiry(BankInquiryOutcome.NotConfigured);

    public Func<BankPaymentOrder, BankSubmitResult> Submit { get; set; } = o => new BankSubmitResult(BankSubmitOutcome.Accepted, "BANK-" + o.ClientReference);

    /// <summary>Mặc định: lệnh đã nhận → hoàn tất, mọi dòng đã chi; chưa nhận → không có lệnh.</summary>
    public Func<BankPaymentOrder?, BankStatusResult> State { get; set; } = o => o is null
        ? new BankStatusResult(BankOrderState.NotFound)
        : new BankStatusResult(BankOrderState.Completed, "BANK-" + o.ClientReference, null,
            o.Lines.Select(l => new BankLineResult(l.LineReference, true, "TX-" + l.LineReference[..6])).ToList());

    public List<BankPaymentOrder> Submitted { get; } = [];

    public BankConnectionStatus Status(string bankCode) => StatusOf(bankCode);

    public Task<BankNameInquiry> InquireNameAsync(string bankCode, string accountNumber, CancellationToken cancellationToken = default) =>
        Task.FromResult(Inquire(bankCode, accountNumber));

    public Task<BankSubmitResult> SubmitAsync(BankPaymentOrder order, CancellationToken cancellationToken = default)
    {
        Submitted.Add(order);
        return Task.FromResult(Submit(order));
    }

    public Task<BankStatusResult> GetStatusAsync(string bankCode, string clientReference, CancellationToken cancellationToken = default) =>
        Task.FromResult(State(Submitted.LastOrDefault(o => o.ClientReference == clientReference)));
}
