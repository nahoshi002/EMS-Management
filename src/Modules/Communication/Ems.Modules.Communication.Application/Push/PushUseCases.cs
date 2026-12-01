using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.Communication.Contracts;
using Ems.Modules.Communication.Domain;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ems.Modules.Communication.Application.Push;

// Thông báo đẩy lên app di động (KT-05 / GĐ 7, chốt 2026-11-14): Expo Push; nội dung chỉ là câu chung không chứa dữ liệu nghiệp vụ.

/// <summary>
/// Cấu hình mục "Push". <see cref="Mode"/>: Disabled (mặc định), File (ghi tệp vào <see cref="FileDirectory"/> – thử nghiệm), Expo (gọi Expo Push API,
/// máy chủ cần ra được internet). <see cref="AccessToken"/> (tùy chọn, khi bật "enhanced push security" trên Expo) đặt qua biến môi trường.
/// </summary>
public sealed class PushOptions
{
    public const string SectionName = "Push";

    public string Mode { get; set; } = "Disabled";
    public string? FileDirectory { get; set; }
    public string ExpoUrl { get; set; } = "https://exp.host/--/api/v2/push/send";
    public string? AccessToken { get; set; }
    public string Title { get; set; } = "EMS";
    public int IntervalSeconds { get; set; } = 60;

    public bool Enabled => !string.Equals(Mode, "Disabled", StringComparison.OrdinalIgnoreCase);
}

/// <summary>Một thông báo đẩy tới một máy. <paramref name="Badge"/> = tổng thông báo chưa đọc.</summary>
public sealed record PushMessage(string Token, string Title, string Body, int Badge);

/// <summary><paramref name="DeviceGone"/>: dịch vụ đẩy báo token không còn hiệu lực (gỡ app) → ngừng máy.</summary>
public sealed record PushTicket(bool Success, string? Error, bool DeviceGone = false);

/// <summary>Nhà cung cấp đẩy theo chế độ (Infrastructure: File, Expo). Trả vé theo đúng thứ tự tin gửi.</summary>
public interface IPushProvider
{
    string Mode { get; }

    Task<IReadOnlyList<PushTicket>> SendAsync(IReadOnlyList<PushMessage> messages, PushOptions options, CancellationToken cancellationToken);
}

/// <summary>App đăng ký máy nhận thông báo đẩy cho tài khoản đang đăng nhập (gọi mỗi lần mở app/đăng nhập).</summary>
[AllowAuthenticated]
public sealed record RegisterMobileDeviceCommand(string PushToken, string Platform, string? DeviceName) : ICommand<MobileDeviceStateDto>;

/// <summary>Đăng xuất: ngừng đẩy tới máy (chỉ máy đang gắn với tài khoản mình).</summary>
[AllowAuthenticated]
public sealed record UnregisterMobileDeviceCommand(string PushToken) : ICommand<MobileDeviceStateDto>;

internal sealed class RegisterMobileDeviceValidator : AbstractValidator<RegisterMobileDeviceCommand>
{
    public RegisterMobileDeviceValidator()
    {
        RuleFor(x => x.PushToken).RequiredText(200);
        RuleFor(x => x.DeviceName).MaximumLength(200);
        RuleFor(x => x.Platform).Must(p => Enum.TryParse<MobileDevicePlatform>(p, true, out _)).WithMessage(_ => Texts.T("Nền tảng là Android hoặc Ios."));
    }
}

internal sealed class UnregisterMobileDeviceValidator : AbstractValidator<UnregisterMobileDeviceCommand>
{
    public UnregisterMobileDeviceValidator() => RuleFor(x => x.PushToken).RequiredText(200);
}

internal sealed class MobileDeviceHandlers(ICommunicationDbContext db, ICurrentUser currentUser, IOptions<PushOptions> options, TimeProvider clock) :
    ICommandHandler<RegisterMobileDeviceCommand, MobileDeviceStateDto>,
    ICommandHandler<UnregisterMobileDeviceCommand, MobileDeviceStateDto>
{
    public async Task<Result<MobileDeviceStateDto>> Handle(RegisterMobileDeviceCommand command, CancellationToken cancellationToken)
    {
        var token = command.PushToken.Trim();
        var now = clock.GetUtcNow();
        var device = await db.MobileDevices.FirstOrDefaultAsync(d => d.PushToken == token, cancellationToken);
        if (device is null) db.MobileDevices.Add(MobileDevice.Register(currentUser.CompanyId, currentUser.UserId, token, Enum.Parse<MobileDevicePlatform>(command.Platform, true), command.DeviceName, now));
        else device.Refresh(currentUser.UserId, Enum.Parse<MobileDevicePlatform>(command.Platform, true), command.DeviceName, now);
        await db.SaveChangesAsync(cancellationToken);
        return new MobileDeviceStateDto(true, options.Value.Enabled);
    }

    public async Task<Result<MobileDeviceStateDto>> Handle(UnregisterMobileDeviceCommand command, CancellationToken cancellationToken)
    {
        var token = command.PushToken.Trim();
        var device = await db.MobileDevices.FirstOrDefaultAsync(d => d.PushToken == token && d.UserId == currentUser.UserId, cancellationToken);
        if (device is { IsActive: true })
        {
            device.Revoke(null);
            await db.SaveChangesAsync(cancellationToken);
        }
        return new MobileDeviceStateDto(false, options.Value.Enabled);
    }
}

/// <summary>
/// Worker (từng công ty): với mỗi máy đang dùng, đếm thông báo chưa đọc của tài khoản tạo sau mốc đã đẩy; có thì đẩy "Bạn có N thông báo mới"
/// (badge = tổng chưa đọc) rồi dời mốc. Lỗi mạng giữ mốc để thử lại lượt sau; token hết hiệu lực → ngừng máy.
/// </summary>
public sealed class PushDispatcher(ICommunicationDbContext db, IEnumerable<IPushProvider> providers, IOptions<PushOptions> options,
    ILogger<PushDispatcher> logger, Ems.BuildingBlocks.Application.Localization.IUserLanguages? languages = null)
{
    public async Task<int> RunAsync(int batchSize, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (!settings.Enabled) return 0;
        var provider = providers.FirstOrDefault(p => string.Equals(p.Mode, settings.Mode, StringComparison.OrdinalIgnoreCase));
        if (provider is null)
        {
            logger.LogWarning("Push:Mode={Mode} không có nhà cung cấp.", settings.Mode);
            return 0;
        }

        // Chỉ máy có thông báo chưa đọc MỚI hơn mốc đã đẩy (tối ưu + sửa lỗi 2026-11-29): trước đây lấy 1.000 máy có mốc cũ nhất bất kể có gì mới –
        // máy không có gì mới không dời mốc nên bị chọn lại mãi, máy thứ 1.001 trở đi không bao giờ được đẩy.
        var notifications = db.Notifications;
        var devices = await db.MobileDevices
            .Where(d => d.Status == MobileDeviceStatus.Active
                        && notifications.Any(n => n.UserId == d.UserId && n.ReadAt == null && n.CreatedAt > (d.NotifiedUntil ?? d.LastSeenAt)))
            .OrderBy(d => d.NotifiedUntil).Take(batchSize)
            .ToListAsync(cancellationToken);
        if (devices.Count == 0) return 0;
        var userIds = devices.Select(d => d.UserId).Distinct().ToList();
        var since = devices.Min(d => d.NotifiedUntil ?? d.LastSeenAt);
        var totals = await db.Notifications.AsNoTracking().Where(n => userIds.Contains(n.UserId) && n.ReadAt == null)
            .GroupBy(n => n.UserId).Select(g => new { UserId = g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.UserId, x => x.Count, cancellationToken);
        var recent = (await db.Notifications.AsNoTracking().Where(n => userIds.Contains(n.UserId) && n.ReadAt == null && n.CreatedAt > since)
            .Select(n => new { n.UserId, n.CreatedAt }).ToListAsync(cancellationToken)).ToLookup(n => n.UserId);

        // Đa ngôn ngữ (ADR-0013): câu đẩy theo ngôn ngữ chủ máy.
        var userLanguages = languages is null ? new Dictionary<Guid, string>() : await languages.GetAsync(userIds, cancellationToken);
        var pending = new List<(MobileDevice Device, PushMessage Message, DateTimeOffset Until)>();
        foreach (var device in devices)
        {
            var mark = device.NotifiedUntil ?? device.LastSeenAt;
            var fresh = recent[device.UserId].Where(n => n.CreatedAt > mark).ToList();
            if (fresh.Count == 0) continue;
            string body;
            using (LanguageContext.Use(userLanguages.GetValueOrDefault(device.UserId))) body = Texts.F("Bạn có {0} thông báo mới", fresh.Count);
            pending.Add((device, new PushMessage(device.PushToken, settings.Title, body, totals.GetValueOrDefault(device.UserId, fresh.Count)), fresh.Max(n => n.CreatedAt)));
        }
        if (pending.Count == 0) return 0;

        IReadOnlyList<PushTicket> tickets;
        try
        {
            tickets = await provider.SendAsync(pending.Select(p => p.Message).ToList(), settings, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        {
            logger.LogWarning(ex, "Gửi thông báo đẩy lỗi; thử lại lượt sau.");
            foreach (var p in pending) p.Device.PushFailed(ex.Message);
            await db.SaveChangesAsync(cancellationToken);
            return 0;
        }

        var sent = 0;
        for (var i = 0; i < pending.Count; i++)
        {
            var (device, _, until) = pending[i];
            var ticket = i < tickets.Count ? tickets[i] : new PushTicket(false, "Không có kết quả từ dịch vụ đẩy.");
            if (ticket.Success)
            {
                device.Pushed(until);
                sent++;
            }
            else if (ticket.DeviceGone) device.Revoke(ticket.Error);
            else device.PushFailed(ticket.Error ?? "Lỗi không rõ.");
        }
        await db.SaveChangesAsync(cancellationToken);
        return sent;
    }
}
