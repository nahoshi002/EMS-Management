using System.Security.Cryptography;
using Ems.BuildingBlocks.Application.Files;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Settings;
using Ems.BuildingBlocks.Infrastructure.Documents;
using Ems.BuildingBlocks.Infrastructure.Security;
using Ems.Modules.Platform.Application;
using Ems.Modules.Platform.Application.Signing;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.Platform.Domain;
using Ems.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Ems.Modules.Platform.Infrastructure.Signing;

/// <summary>
/// Thực hiện MỘT lượt ký (chạy trong Worker, ngoài transaction – quy tắc 8): lấy chứng thư → dựng PDF có khung chữ ký → gửi hash tới CA → chờ người ký xác
/// nhận trên app (hỏi trạng thái theo chu kỳ, tối đa <see cref="SmartCaOptions.ConfirmTimeoutSeconds"/>) → kiểm chữ ký → lưu bản đã ký → báo phân hệ nguồn.
/// </summary>
public sealed class SigningExecutor(
    IPlatformDbContext db,
    IFileStore files,
    ISettingsSecrets secrets,
    IOptions<SmartCaOptions> options,
    IOptions<PdfFontOptions> fonts,
    IServiceProvider services,
    IEnumerable<ISigningCompletionHandler> handlers,
    TimeProvider clock,
    ILogger<SigningExecutor> logger)
{
    public async Task ExecuteAsync(Guid requestId, CancellationToken cancellationToken)
    {
        var request = await db.SigningRequests.FirstOrDefaultAsync(r => r.Id == requestId, cancellationToken);
        if (request is null || request.Status != SigningRequestStatus.Pending || request.IsClaimed) return;
        // Worker đọc lại cấu hình theo chu kỳ (30 giây) – chưa thấy ký số bật thì để lượt chờ, không nhận (quá 10 phút mới báo lỗi).
        if (!options.Value.Enabled) return;
        // Nhận lượt trước khi gọi CA: hai Worker cùng thấy lượt Pending thì chỉ một bên lưu được (Row_Version).
        request.Claim(clock.GetUtcNow().AddSeconds(Math.Clamp(options.Value.ConfirmTimeoutSeconds, 30, 900) + 120));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return;
        }
        try
        {
            await SignAsync(request, cancellationToken);
        }
        catch (SigningStoppedException ex)
        {
            await StopAsync(request, Enum.Parse<SigningRequestStatus>(ex.Status), ex.Message);
        }
        catch (SmartCaException ex)
        {
            await StopAsync(request, SigningRequestStatus.Failed, ex.Message);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "Lượt ký số {RequestId} lỗi.", request.Id);
            await StopAsync(request, SigningRequestStatus.Failed, "Lỗi khi ký số: " + (ex.InnerException ?? ex).Message);
        }
    }

    private async Task SignAsync(SigningRequest request, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (!settings.Enabled) throw new SigningStoppedException("Failed", "Ký số VNPT SmartCA đã bị tắt trên Cấu hình hệ thống.");
        var client = Client(settings);
        var userId = request.SignerProtected is { } p ? secrets.Unprotect(p) : null;
        if (string.IsNullOrEmpty(userId)) throw new SigningStoppedException("Failed", "Không đọc được số định danh người ký (khóa chủ đã đổi?) – tạo lượt ký mới.");

        var certificate = await client.GetCertificateAsync(userId, cancellationToken)
            ?? throw new SigningStoppedException("Failed", "Không tìm thấy chứng thư số SmartCA còn hiệu lực cho số định danh đã nhập.");
        var signerName = certificate.Certificate.GetNameInfo(System.Security.Cryptography.X509Certificates.X509NameType.SimpleName, false);
        await using var input = await files.OpenReadAsync(request.InputFileKey, cancellationToken)
            ?? throw new SigningStoppedException("Failed", "Không tìm thấy tệp cần ký trong kho tệp.");
        using var buffer = new MemoryStream();
        await input.CopyToAsync(buffer, cancellationToken);

        var now = clock.GetUtcNow();
        var deadline = now.AddSeconds(Math.Clamp(settings.ConfirmTimeoutSeconds, 30, 900));
        byte[] RemoteSign(byte[] hash) => WaitForSignatureAsync(client, request, userId, certificate, signerName, hash, deadline, cancellationToken)
            .GetAwaiter().GetResult();
        // PDFsharp gọi bộ ký đồng bộ trong lúc ghi tệp – chạy trên luồng nền riêng.
        var signed = await Task.Run(() => PdfSmartCaSigner.SignAsync(buffer.ToArray(), certificate, signerName, now, fonts.Value, RemoteSign), cancellationToken);

        using var output = new MemoryStream(signed);
        var stored = await files.PutAsync(request.CompanyId, output, cancellationToken);
        request.Complete(stored.StorageKey, clock.GetUtcNow());
        db.RecordAccess("Signing_Request", request.Id, "Sign",
            new { sourceType = request.SourceType, sourceId = request.SourceId, signer = signerName, serial = certificate.SerialNumber });
        await db.SaveChangesAsync(CancellationToken.None);

        if (request.SourceId is { } sourceId && handlers.FirstOrDefault(h => h.SourceType == request.SourceType) is { } handler)
        {
            var result = await handler.OnSignedAsync(new SignedFile(request.Id, sourceId, stored.StorageKey, request.FileName, stored.SizeBytes, stored.Sha256,
                signerName, request.CreatedByUserId ?? Guid.Empty), CancellationToken.None);
            if (result.IsFailure)
            {
                request.NoteSourceError(result.Error.Message);
                await db.SaveChangesAsync(CancellationToken.None);
            }
        }
    }

    private async Task<byte[]> WaitForSignatureAsync(ISmartCaClient client, SigningRequest request, string userId, SmartCaCertificate certificate,
        string signerName, byte[] hash, DateTimeOffset deadline, CancellationToken cancellationToken)
    {
        var transactionId = await client.SignHashAsync(userId, certificate.SerialNumber, hash, request.DisplayCode,
            request.Description ?? request.FileName, cancellationToken);
        request.WaitForConfirmation(transactionId, signerName, certificate.SerialNumber, deadline);
        await db.SaveChangesAsync(CancellationToken.None);

        var poll = TimeSpan.FromSeconds(Math.Clamp(options.Value.PollSeconds, 1, 30));
        string? last = null;
        while (true)
        {
            var status = await client.GetStatusAsync(transactionId, cancellationToken);
            last = status.Message ?? last;
            switch (status.State)
            {
                case "Signed" when status.Signature is { } signature:
                    return signature;
                case "Rejected":
                    throw new SigningStoppedException("Rejected", "Người ký đã từ chối giao dịch trên app VNPT SmartCA.");
                case "Expired":
                    throw new SigningStoppedException("Expired", "Giao dịch ký số đã hết hạn trên VNPT SmartCA.");
                case "Failed":
                    throw new SigningStoppedException("Failed", status.Message ?? "VNPT SmartCA báo lỗi.");
            }
            if (clock.GetUtcNow() >= deadline)
                throw new SigningStoppedException("Expired", "Quá thời gian chờ người ký xác nhận trên app VNPT SmartCA" + (last is null ? "." : $" ({last})."));
            await Task.Delay(poll, clock, cancellationToken);
        }
    }

    private ISmartCaClient Client(SmartCaOptions settings) => settings.Mode.Equals("Fake", StringComparison.OrdinalIgnoreCase)
        ? services.GetRequiredService<FakeSmartCaClient>()
        : services.GetRequiredService<ISmartCaClient>();

    private async Task StopAsync(SigningRequest request, SigningRequestStatus status, string error)
    {
        request.Stop(status, error, clock.GetUtcNow());
        db.RecordAccess("Signing_Request", request.Id, status.ToString(), new { error });
        await db.SaveChangesAsync(CancellationToken.None);
    }
}

/// <summary>
/// Tiến trình nền của Worker cho lượt ký số: mỗi 3 giây nhận lượt Pending (mọi công ty), chạy song song tối đa 8 lượt (mỗi lượt có thể chờ người ký vài phút –
/// không dùng vòng tác vụ định kỳ chạy tuần tự). Khởi động lại Worker: lượt đang chờ xác nhận bị đánh dấu lỗi (người ký tạo lượt mới).
/// </summary>
public sealed class SigningProcessor(IServiceScopeFactory scopes, TimeProvider clock, ILogger<SigningProcessor> logger) : BackgroundService
{
    private const int MaxParallel = 8;
    private readonly HashSet<Guid> _running = [];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(3), clock);
        do
        {
            await FailInterruptedAsync(stoppingToken);
            try
            {
                foreach (var (id, companyId, userId) in await PendingAsync(stoppingToken))
                {
                    lock (_running)
                    {
                        if (_running.Count >= MaxParallel || !_running.Add(id)) continue;
                    }
                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            using var scope = scopes.CreateScope();
                            scope.ServiceProvider.GetService<BackgroundCurrentUser>()?.RunAs(companyId, userId);
                            await scope.ServiceProvider.GetRequiredService<SigningExecutor>().ExecuteAsync(id, stoppingToken);
                        }
                        catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                        {
                            logger.LogError(ex, "Lượt ký số {RequestId} lỗi.", id);
                        }
                        finally
                        {
                            lock (_running) _running.Remove(id);
                        }
                    }, CancellationToken.None);
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Không đọc được lượt ký số chờ xử lý.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task<List<(Guid Id, Guid CompanyId, Guid? UserId)>> PendingAsync(CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        return (await db.SigningRequests.IgnoreQueryFilters().AsNoTracking().Where(r => r.Status == SigningRequestStatus.Pending && r.ExpiresAt == null)
                .OrderBy(r => r.CreatedAt).Take(MaxParallel * 2).Select(r => new { r.Id, r.CompanyId, r.CreatedByUserId }).ToListAsync(cancellationToken))
            .Select(r => (r.Id, r.CompanyId, r.CreatedByUserId)).ToList();
    }

    /// <summary>
    /// Lượt đã được nhận nhưng quá hạn mà chưa kết thúc (Worker dừng giữa chừng – luồng ký PDF đã mất) → Failed, xóa số định danh. Chỉ lượt QUÁ HẠN nên an
    /// toàn khi hai Worker cùng chạy.
    /// </summary>
    private async Task FailInterruptedAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
            var now = clock.GetUtcNow();
            var cutoff = now.AddMinutes(-2);
            var unclaimedCutoff = now.AddMinutes(-10);
            var stale = await db.SigningRequests.IgnoreQueryFilters()
                .Where(r => ((r.Status == SigningRequestStatus.Pending || r.Status == SigningRequestStatus.Waiting_Confirm) && r.ExpiresAt != null && r.ExpiresAt < cutoff)
                    || (r.Status == SigningRequestStatus.Pending && r.ExpiresAt == null && r.CreatedAt < unclaimedCutoff))
                .ToListAsync(cancellationToken);
            foreach (var request in stale)
                request.Stop(SigningRequestStatus.Failed, request.IsClaimed
                    ? "Lượt ký bị gián đoạn (Worker dừng trong lúc ký) – hãy ký lại."
                    : "Quá 10 phút chưa xử lý được (ký số đang tắt hoặc Worker không chạy) – kiểm tra cấu hình rồi ký lại.", now);
            if (stale.Count > 0) await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "Không đánh dấu được lượt ký số bị gián đoạn.");
        }
    }
}
