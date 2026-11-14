using Ems.Modules.Communication.Application.Channels;
using Ems.Modules.Communication.Domain;

namespace Ems.UnitTests.Support;

/// <summary>Nhà cung cấp kênh giả lập cho test: ghi nhớ tin, có thể buộc lỗi tạm thời cho số kết thúc bằng "000".</summary>
public sealed class FakeChannelProvider(ChannelMessageChannel channel) : IChannelProvider
{
    public List<(ChannelMessageChannel Channel, string Address, string Body)> Sent { get; } = [];

    public ChannelMessageChannel Channel => channel;

    public string Mode => "Fake";

    public Task<ChannelSendResult> SendAsync(ChannelMessage message, ChannelProviderOptions options, CancellationToken cancellationToken)
    {
        if (message.Address.EndsWith("000", StringComparison.Ordinal)) return Task.FromResult(new ChannelSendResult(false, null, "Nhà cung cấp tạm lỗi"));
        Sent.Add((message.Channel, message.Address, message.Body));
        return Task.FromResult(new ChannelSendResult(true, $"fake-{Sent.Count}", null));
    }
}
