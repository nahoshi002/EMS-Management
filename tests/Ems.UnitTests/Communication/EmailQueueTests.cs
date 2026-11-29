using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Communication.Application;
using Ems.Modules.Communication.Application.Channels;
using Ems.Modules.Communication.Application.Sending;
using Ems.Modules.Communication.Domain;
using Ems.UnitTests.Support;

namespace Ems.UnitTests.Communication;

/// <summary>Hàng chờ email (2026-11-28): mọi thư trong phạm vi đợt gửi được xem, lọc trạng thái / người nhận / thời gian, đếm theo trạng thái.</summary>
public sealed class EmailQueueTests : IDisposable
{
    private readonly TestApp _app = new();

    public void Dispose() => _app.Dispose();

    private async Task QueueAsync(string address) =>
        Assert.True((await _app.Send(new SendDeliveryTestCommand("Email", address, null))).IsSuccess);

    private Task<EmailQueueItemDto[]> ListAsync(EmailMessageStatus? status = null, string? search = null, DateTimeOffset? from = null) =>
        _app.Send(new ListEmailQueueQuery(new PageRequest(), status, search, from, null)).ContinueWith(t => t.Result.Value.Items.ToArray());

    [Fact]
    public async Task Lists_every_message_with_address_status_and_attempt_count()
    {
        await QueueAsync("a@benhvien.test");
        await QueueAsync("b@benhvien.test");

        var items = await ListAsync();
        Assert.Equal(["a@benhvien.test", "b@benhvien.test"], items.Select(i => i.Address).Order());
        Assert.All(items, i => Assert.Equal(("Queued", 0, (string?)null), (i.Status, i.Attempts, i.LastError)));
        Assert.Equal([new EmailQueueCountDto("Queued", 2)], (await _app.Send(new GetEmailQueueSummaryQuery())).Value);
    }

    [Fact]
    public async Task Filters_by_status_recipient_and_creation_time()
    {
        await QueueAsync("a@benhvien.test");
        await QueueAsync("b@benhvien.test");

        Assert.Equal(2, (await ListAsync(EmailMessageStatus.Queued)).Length);
        Assert.Empty(await ListAsync(EmailMessageStatus.Unknown));
        Assert.Equal("b@benhvien.test", Assert.Single(await ListAsync(search: "b@benhvien")).Address);
        Assert.Empty(await ListAsync(from: _app.Clock.GetUtcNow().AddMinutes(1)));
    }

    [Fact]
    public async Task Newest_message_comes_first()
    {
        await QueueAsync("old@benhvien.test");
        _app.Clock.Now = _app.Clock.Now.AddMinutes(5);
        await QueueAsync("new@benhvien.test");

        Assert.Equal(["new@benhvien.test", "old@benhvien.test"], (await ListAsync()).Select(i => i.Address));
    }

    [Fact]
    public async Task Self_scope_only_sees_messages_of_own_campaigns()
    {
        await QueueAsync("a@benhvien.test");
        _app.User.UserId = Guid.NewGuid();
        _app.Permissions.Scopes[CommunicationPermissions.MessageRead] = [new PermissionScope(ScopeTypes.Self, null)];

        Assert.Empty(await ListAsync());
        Assert.Empty((await _app.Send(new GetEmailQueueSummaryQuery())).Value);
    }

    [Fact]
    public async Task Requires_message_read_permission()
    {
        _app.Permissions.Denied.Add(CommunicationPermissions.MessageRead);

        Assert.True((await _app.Send(new ListEmailQueueQuery(new PageRequest(), null, null, null, null))).IsFailure);
    }
}
