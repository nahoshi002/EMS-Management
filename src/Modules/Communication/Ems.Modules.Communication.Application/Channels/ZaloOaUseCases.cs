using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Communication.Contracts;
using Ems.Modules.Communication.Domain;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ems.Modules.Communication.Application.Channels;

// Zalo OA OpenAPI (tài liệu developers.zalo.me, đối chiếu 2026-11-23):
// - Gửi tin Tư vấn: POST https://openapi.zalo.me/v3.0/oa/message/cs, header access_token, body { recipient.user_id, message.text ≤ 2.000 ký tự };
//   chỉ gửi được khi người dùng tương tác với OA trong 7 ngày (miễn phí trong 48 giờ kể từ tương tác cuối).
// - Access token 25 giờ; refresh token 3 tháng, dùng MỘT lần: POST https://oauth.zaloapp.com/v4/oa/access_token (form refresh_token, app_id,
//   grant_type=refresh_token; header secret_key) trả access_token, refresh_token mới, expires_in (giây).

/// <summary>Cặp token Zalo trả về khi làm mới.</summary>
public sealed record ZaloTokenPair(string AccessToken, string RefreshToken, int ExpiresInSeconds);

/// <summary>Zalo từ chối làm mới. <paramref name="Rejected"/> = refresh token không còn dùng được (phải kết nối lại); false = lỗi mạng/tạm thời.</summary>
public sealed class ZaloOAuthException(string message, bool rejected) : Exception(message)
{
    public bool Rejected { get; } = rejected;
}

/// <summary>Gọi máy chủ OAuth của Zalo (Infrastructure).</summary>
public interface IZaloOAuthClient
{
    Task<ZaloTokenPair> RefreshAsync(string appId, string secretKey, string refreshToken, string? url, CancellationToken cancellationToken);
}

/// <summary>Mã hóa token trước khi lưu CSDL (khóa dẫn xuất từ Channels:Zalo:SecretKey – Infrastructure).</summary>
public interface IZaloTokenProtector
{
    string Protect(string token);

    /// <summary>null khi không giải mã được (đổi SecretKey) → phải kết nối lại.</summary>
    string? Unprotect(string protectedToken);
}

/// <summary>Trạng thái kết nối Zalo OA (không bao giờ trả token).</summary>
/// <param name="AppConfigured">Đã đặt Channels:Zalo:AppId + SecretKey.</param>
/// <param name="WebhookConfigured">Đã đặt Channels:Zalo:WebhookSecretKey (nhận sự kiện người quan tâm).</param>
/// <param name="InfoRequestConfigured">Đã đặt Channels:Zalo:InfoRequestImageUrl (gửi mẫu yêu cầu chia sẻ thông tin).</param>
/// <param name="Mode">Channels:Zalo:Mode (Disabled, File, Http).</param>
public sealed record ZaloOaStatusDto(bool AppConfigured, string Status, string? OaId, DateTimeOffset? AccessTokenExpiresAt, DateTimeOffset? RefreshTokenExpiresAt,
    DateTimeOffset? LastRefreshedAt, string? LastError, bool LegacyStaticToken, bool WebhookConfigured = false, bool InfoRequestConfigured = false,
    string Mode = "Disabled");

[RequirePermission(CommunicationPermissions.ChannelMessageRead)]
public sealed record GetZaloOaStatusQuery : IQuery<ZaloOaStatusDto>;

/// <summary>Kết nối (lại) Zalo OA bằng refresh token lấy từ Zalo API Explorer / OAuth v4: EMS làm mới ngay để kiểm tra và bắt đầu vòng tự làm mới.</summary>
[RequirePermission(CommunicationPermissions.ZaloOaManage)]
public sealed record ConnectZaloOaCommand(string RefreshToken, string? OaId) : ICommand<ZaloOaStatusDto>;

[RequirePermission(CommunicationPermissions.ZaloOaManage)]
public sealed record DisconnectZaloOaCommand : ICommand<ZaloOaStatusDto>;

/// <summary>
/// Cấp access token Zalo OA cho công ty hiện tại: dùng token đã lưu khi còn hạn, gần hết hạn (hoặc Zalo báo token hỏng) thì làm mới bằng refresh token và
/// lưu ngay cặp token mới. Làm mới chạy trong <see cref="IExclusiveSection"/> (không transaction) vì refresh token chỉ dùng được một lần.
/// Chưa có kết nối nhưng có Channels:Zalo:AccessToken (cách cấu hình cũ) → dùng token đó.
/// </summary>
public sealed class ZaloTokenProvider(
    ICommunicationDbContext db,
    ICurrentUser currentUser,
    IExclusiveSection exclusive,
    IZaloOAuthClient oauth,
    IZaloTokenProtector protector,
    IOptions<ChannelOptions> options,
    TimeProvider clock,
    ILogger<ZaloTokenProvider> logger)
{
    /// <summary>Làm mới khi access token còn dưới mức này.</summary>
    public static readonly TimeSpan RefreshMargin = TimeSpan.FromHours(2);

    public async Task<Result<string>> GetAccessTokenAsync(bool forceRefresh, CancellationToken cancellationToken)
    {
        var settings = options.Value.Zalo;
        var connection = await db.ZaloOAConnections.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        if (connection is null || connection.Status == ZaloOAConnectionStatus.Disconnected)
            return string.IsNullOrWhiteSpace(settings.AccessToken) ? ZaloOaErrors.NotConnected : settings.AccessToken!;
        if (connection.Status != ZaloOAConnectionStatus.Active) return ZaloOaErrors.NotConnected;
        if (!forceRefresh && connection.HasUsableAccessToken(clock.GetUtcNow(), RefreshMargin) && protector.Unprotect(connection.AccessToken!) is { } cached)
            return cached;
        return await RefreshAsync(forceRefresh ? connection.AccessToken : null, cancellationToken);
    }

    /// <summary>
    /// Làm mới trong đoạn độc quyền. <paramref name="rejectedAccessToken"/>: token vừa bị Zalo báo hỏng – nếu tiến trình khác đã làm mới (token đã khác) thì
    /// dùng luôn token mới, không làm mới lần nữa.
    /// </summary>
    public Task<Result<string>> RefreshAsync(string? rejectedAccessToken, CancellationToken cancellationToken) =>
        exclusive.RunAsync(db, $"ZaloOaToken:{currentUser.CompanyId}", async () =>
        {
            var settings = options.Value.Zalo;
            var connection = await db.ZaloOAConnections.FirstOrDefaultAsync(cancellationToken);
            // Đã nằm trong DbContext từ trước (vd lô gửi tin) thì EF trả bản cũ: đọc lại giá trị mới nhất sau khi có khóa – tiến trình khác có thể vừa làm mới.
            if (connection is not null)
                await db.ZaloOAConnections.GetService<ICurrentDbContext>().Context.Entry(connection).ReloadAsync(cancellationToken);
            if (connection is null || connection.Status != ZaloOAConnectionStatus.Active || connection.RefreshToken is null)
                return Result.Failure<string>(ZaloOaErrors.NotConnected);
            var now = clock.GetUtcNow();
            if (connection.HasUsableAccessToken(now, RefreshMargin) && connection.AccessToken != rejectedAccessToken
                && protector.Unprotect(connection.AccessToken!) is { } fresh)
                return Result.Success(fresh);
            if (string.IsNullOrWhiteSpace(settings.AppId) || string.IsNullOrWhiteSpace(settings.SecretKey)) return Result.Failure<string>(ZaloOaErrors.NotConfigured);

            var refreshToken = protector.Unprotect(connection.RefreshToken);
            if (refreshToken is null)
            {
                connection.RefreshFailed("Không giải mã được refresh token đã lưu (Channels:Zalo:SecretKey đã đổi?) – kết nối lại.", reconnectRequired: true);
                await db.SaveChangesAsync(cancellationToken);
                return Result.Failure<string>(ZaloOaErrors.NotConnected);
            }
            try
            {
                var pair = await oauth.RefreshAsync(settings.AppId!, settings.SecretKey!, refreshToken, settings.OAuthUrl, cancellationToken);
                connection.Refreshed(protector.Protect(pair.AccessToken), now.AddSeconds(Math.Max(60, pair.ExpiresInSeconds)), protector.Protect(pair.RefreshToken), now);
                await db.SaveChangesAsync(cancellationToken); // lưu ngay: refresh token cũ đã mất hiệu lực phía Zalo
                return Result.Success(pair.AccessToken);
            }
            catch (ZaloOAuthException ex)
            {
                logger.LogWarning("Làm mới token Zalo OA thất bại ({Rejected}): {Error}", ex.Rejected, ex.Message);
                connection.RefreshFailed(ex.Message, ex.Rejected);
                await db.SaveChangesAsync(cancellationToken);
                return Result.Failure<string>(ex.Rejected ? ZaloOaErrors.RefreshRejected(ex.Message) : Error.Conflict("ZALO_OA_UNREACHABLE", ex.Message));
            }
        }, cancellationToken);

    /// <summary>
    /// Gọi một API Zalo với access token hiện tại; Zalo báo token hỏng/hết hạn (-216, -220, -124) → làm mới và gọi lại một lần. Lỗi Zalo khác →
    /// lỗi nghiệp vụ kèm diễn giải (không ném).
    /// </summary>
    public async Task<Result<T>> CallAsync<T>(Func<string, Task<T>> call, CancellationToken cancellationToken)
    {
        var token = await GetAccessTokenAsync(forceRefresh: false, cancellationToken);
        if (token.IsFailure) return token.Error;
        try
        {
            return await call(token.Value);
        }
        catch (ZaloApiException ex) when (ex.TokenRejected)
        {
            var renewed = await GetAccessTokenAsync(forceRefresh: true, cancellationToken);
            if (renewed.IsFailure) return renewed.Error;
            try
            {
                return await call(renewed.Value);
            }
            catch (ZaloApiException again)
            {
                return ZaloOaErrors.ApiFailed(again.Message);
            }
        }
        catch (ZaloApiException ex)
        {
            return ZaloOaErrors.ApiFailed(ex.Message);
        }
    }

    /// <summary>Worker giữ vòng làm mới chạy kể cả khi không gửi tin (refresh token chỉ sống 3 tháng kể từ lần cấp gần nhất).</summary>
    public async Task<bool> KeepAliveAsync(CancellationToken cancellationToken)
    {
        var connection = await db.ZaloOAConnections.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        if (connection is null || connection.Status != ZaloOAConnectionStatus.Active) return false;
        if (connection.HasUsableAccessToken(clock.GetUtcNow(), RefreshMargin)) return false;
        return (await RefreshAsync(null, cancellationToken)).IsSuccess;
    }
}

internal sealed class ZaloOaHandlers(ICommunicationDbContext db, ICurrentUser currentUser, ZaloTokenProvider tokens, IZaloTokenProtector protector,
    IOptions<ChannelOptions> options, TimeProvider clock) :
    IQueryHandler<GetZaloOaStatusQuery, ZaloOaStatusDto>,
    ICommandHandler<ConnectZaloOaCommand, ZaloOaStatusDto>,
    ICommandHandler<DisconnectZaloOaCommand, ZaloOaStatusDto>
{
    public async Task<Result<ZaloOaStatusDto>> Handle(GetZaloOaStatusQuery query, CancellationToken cancellationToken) =>
        Status(await db.ZaloOAConnections.AsNoTracking().FirstOrDefaultAsync(cancellationToken));

    public async Task<Result<ZaloOaStatusDto>> Handle(ConnectZaloOaCommand command, CancellationToken cancellationToken)
    {
        var settings = options.Value.Zalo;
        if (string.IsNullOrWhiteSpace(settings.AppId) || string.IsNullOrWhiteSpace(settings.SecretKey)) return ZaloOaErrors.NotConfigured;
        if (string.IsNullOrWhiteSpace(command.RefreshToken)) return Error.Validation("refreshToken", "Dán refresh token lấy từ Zalo API Explorer.");
        var connection = await db.ZaloOAConnections.FirstOrDefaultAsync(cancellationToken);
        if (connection is null)
        {
            connection = ZaloOAConnection.Create(currentUser.CompanyId);
            db.ZaloOAConnections.Add(connection);
        }
        connection.Connect(protector.Protect(command.RefreshToken.Trim()), command.OaId, clock.GetUtcNow());
        db.RecordAccess("Zalo_OA_Connection", connection.Id, "Connect", new { command.OaId });
        await db.SaveChangesAsync(cancellationToken);

        // Làm mới ngay: kiểm tra refresh token và lấy access token đầu tiên (refresh token dán vào đã được dùng – Zalo trả token mới).
        var first = await tokens.RefreshAsync(null, cancellationToken);
        var saved = await db.ZaloOAConnections.AsNoTracking().FirstAsync(cancellationToken);
        return first.IsFailure ? first.Error : Status(saved);
    }

    public async Task<Result<ZaloOaStatusDto>> Handle(DisconnectZaloOaCommand command, CancellationToken cancellationToken)
    {
        var connection = await db.ZaloOAConnections.FirstOrDefaultAsync(cancellationToken);
        if (connection is null) return Status(null);
        connection.Disconnect();
        db.RecordAccess("Zalo_OA_Connection", connection.Id, "Disconnect", null);
        await db.SaveChangesAsync(cancellationToken);
        return Status(connection);
    }

    private ZaloOaStatusDto Status(ZaloOAConnection? c)
    {
        var settings = options.Value.Zalo;
        return new ZaloOaStatusDto(!string.IsNullOrWhiteSpace(settings.AppId) && !string.IsNullOrWhiteSpace(settings.SecretKey),
            (c?.Status ?? ZaloOAConnectionStatus.Disconnected).ToString(), c?.OAId, c?.AccessTokenExpiresAt, c?.RefreshTokenExpiresAt, c?.LastRefreshedAt,
            c?.LastError, (c is null || c.Status == ZaloOAConnectionStatus.Disconnected) && !string.IsNullOrWhiteSpace(settings.AccessToken),
            !string.IsNullOrWhiteSpace(settings.WebhookSecretKey), !string.IsNullOrWhiteSpace(settings.InfoRequestImageUrl), settings.Mode);
    }
}
