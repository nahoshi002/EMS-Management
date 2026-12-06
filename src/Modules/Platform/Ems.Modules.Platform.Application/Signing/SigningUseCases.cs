using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Files;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Settings;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.Platform.Domain;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Ems.Modules.Platform.Application.Signing;

// Ký số VNPT SmartCA – API SP769 (tài liệu tích hợp VNPT SmartCA v4.0, 03/05/2024; mã mẫu Java SmartCA769 21/10/2025). Quyết định chủ dự án 2026-11-28:
// ký văn bản DOC và báo cáo PDF; người ký nhập số định danh mỗi lần; khung chữ ký hiện; văn bản giữ trạng thái quy trình, chỉ thêm trạng thái ký số.

/// <summary>Cấu hình mục "Signing:SmartCa" (sửa trên Cấu hình hệ thống → Ký số VNPT SmartCA).</summary>
public sealed class SmartCaOptions
{
    public const string SectionName = "Signing:SmartCa";
    public const string UatUrl = "https://rmgateway.vnptit.vn/sca/sp769";
    public const string ProductionUrl = "https://gwsca.vnpt.vn/sca/sp769";

    /// <summary>Disabled (mặc định), Fake (giả lập – tự tạo chứng thư thử, không ký thật), Http (gọi VNPT SmartCA).</summary>
    public string Mode { get; set; } = "Disabled";

    public string BaseUrl { get; set; } = UatUrl;

    /// <summary>sp_id do VNPT cấp cho bệnh viện.</summary>
    public string? SpId { get; set; }

    /// <summary>sp_password do VNPT cấp – bí mật (mã hóa trên màn hình hoặc biến môi trường).</summary>
    public string? SpPassword { get; set; }

    /// <summary>Thời gian chờ người ký xác nhận trên app (mã mẫu VNPT: 24 lần × 10 giây; giao dịch CA hết hạn sau khoảng 300 giây).</summary>
    public int ConfirmTimeoutSeconds { get; set; } = 300;

    public int PollSeconds { get; set; } = 5;

    public bool Enabled => Mode.Equals("Fake", StringComparison.OrdinalIgnoreCase)
        || (Mode.Equals("Http", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(SpId) && !string.IsNullOrWhiteSpace(SpPassword));
}

internal sealed partial class DigitalSigningService(IPlatformDbContext db, ICurrentUser currentUser, IFileStore files, ISettingsSecrets secrets,
    IOptions<SmartCaOptions> options, ISignerIdentity signerIdentity) : IDigitalSigningService
{
    public const long MaxBytes = 20 * 1024 * 1024;

    public bool IsEnabled => options.Value.Enabled;

    public async Task<Result<SigningRequestInfo>> StartAsync(StartSigningRequest request, CancellationToken cancellationToken = default)
    {
        if (!IsEnabled) return SigningErrors.Disabled;
        if (!secrets.Available) return SigningErrors.NeedsMasterKey;
        var signer = request.SignerIdNumber?.Trim() ?? "";
        if (!SignerId().IsMatch(signer)) return SigningErrors.SignerIdInvalid;
        // Chốt bảo mật 2026-12-06: chỉ ký bằng số định danh của chính mình – không gửi yêu cầu ký tới điện thoại của người khác.
        var own = await signerIdentity.OwnIdentityNumberAsync(cancellationToken);
        if (own is null) return SigningErrors.SignerNotEmployee;
        if (!string.Equals(own, signer, StringComparison.OrdinalIgnoreCase)) return SigningErrors.SignerNotSelf;
        if (request.Pdf.Length > MaxBytes) return SigningErrors.FileTooLarge;
        if (!await IsPdfAsync(request.Pdf, cancellationToken)) return SigningErrors.NotPdf;
        if (request.SourceId is { } sourceId && await db.SigningRequests.AnyAsync(r => r.SourceType == request.SourceType && r.SourceId == sourceId
                && (r.Status == SigningRequestStatus.Pending || r.Status == SigningRequestStatus.Waiting_Confirm), cancellationToken))
            return SigningErrors.AlreadyActive;

        // Ghi tệp TRƯỚC transaction CSDL (quy tắc 8); kho chỉ ghi thêm.
        var stored = await files.PutAsync(currentUser.CompanyId, request.Pdf, cancellationToken);
        var signing = SigningRequest.Create(currentUser.CompanyId, request.SourceType, request.SourceId, request.FileName, stored.StorageKey, NewDisplayCode(),
            request.Description, secrets.Protect(signer));
        db.SigningRequests.Add(signing);
        // Nhật ký: không ghi số định danh (chỉ ghi nguồn, tệp, mã hiển thị).
        db.RecordAccess("Signing_Request", null, "Create",
            new { sourceType = request.SourceType, sourceId = request.SourceId, fileName = signing.FileName, displayCode = signing.DisplayCode });
        await db.SaveChangesAsync(cancellationToken);
        return signing.ToInfo();
    }

    public async Task<IReadOnlyList<SigningRequestInfo>> GetLatestAsync(string sourceType, IReadOnlyCollection<Guid> sourceIds, CancellationToken cancellationToken = default)
    {
        var ids = sourceIds.Distinct().ToList();
        var rows = await db.SigningRequests.AsNoTracking().Where(r => r.SourceType == sourceType && r.SourceId != null && ids.Contains(r.SourceId.Value))
            .ToListAsync(cancellationToken);
        return rows.GroupBy(r => r.SourceId).Select(g => g.OrderByDescending(r => r.CreatedAt).First().ToInfo()).ToList();
    }

    internal static async Task<bool> IsPdfAsync(Stream pdf, CancellationToken cancellationToken)
    {
        var head = new byte[5];
        pdf.Position = 0;
        var read = await pdf.ReadAtLeastAsync(head, 5, throwOnEndOfStream: false, cancellationToken);
        pdf.Position = 0;
        return read == 5 && head is [(byte)'%', (byte)'P', (byte)'D', (byte)'F', (byte)'-'];
    }

    /// <summary>Mã ngắn người ký đối chiếu giữa EMS và app VNPT SmartCA (doc_id).</summary>
    private static string NewDisplayCode() => "EMS-" + RandomNumberGenerator.GetString("ABCDEFGHJKLMNPQRSTUVWXYZ23456789", 6);

    [GeneratedRegex("^[0-9A-Za-z-]{6,20}$")]
    private static partial Regex SignerId();
}

/// <summary>Số CCCD trên hồ sơ nhân viên gắn với tài khoản đang đăng nhập (null nếu không gắn nhân viên hoặc chưa có số).</summary>
public interface ISignerIdentity
{
    Task<string?> OwnIdentityNumberAsync(CancellationToken cancellationToken);
}

internal sealed class SignerIdentity(ICurrentUser currentUser, Ems.Modules.Security.Contracts.ISecurityModuleApi security,
    Ems.Modules.HumanResource.Contracts.IHumanResourceModuleApi humanResource) : ISignerIdentity
{
    public async Task<string?> OwnIdentityNumberAsync(CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated) return null;
        var employeeId = await security.GetLinkedEmployeeIdAsync(currentUser.UserId, cancellationToken);
        if (employeeId is null) return null;
        var number = (await humanResource.GetIdentityNumberAsync(employeeId.Value, cancellationToken))?.Trim();
        return string.IsNullOrEmpty(number) ? null : number;
    }
}

internal static class SigningMappings
{
    public static SigningRequestInfo ToInfo(this SigningRequest r) => new(r.Id, r.SourceType, r.SourceId, r.FileName, r.Status.ToString(), r.DisplayCode,
        r.SignerName, r.Error, r.ExpiresAt, r.CreatedAt, r.CompletedAt);
}

// ---- API: báo cáo PDF tải về, lượt ký của tôi, tải bản đã ký ----

/// <summary>
/// Ký số một báo cáo PDF người dùng vừa tải từ EMS (nút "Ký số PDF" cạnh "Tải PDF"). Người ký ký bằng chứng thư của chính mình; mọi người dùng đã đăng nhập
/// được dùng (quyền xem báo cáo đã kiểm khi tải tệp), lượt ký và tệp đã ký chỉ người yêu cầu xem/tải được.
/// </summary>
[AllowAuthenticated]
public sealed record StartFileSigningCommand(string FileName, Stream Pdf, string SignerIdNumber, string? Description) : ICommand<SigningRequestInfo>;

/// <summary>Một lượt ký của tôi (để theo dõi xác nhận trên app).</summary>
[AllowAuthenticated]
public sealed record GetMySigningRequestQuery(Guid Id) : IQuery<SigningRequestInfo>;

/// <summary>Các lượt ký của tôi, mới nhất trước (tối đa 200).</summary>
[AllowAuthenticated]
public sealed record ListMySigningRequestsQuery : IQuery<IReadOnlyList<SigningRequestInfo>>;

public sealed record SignedFileContent(Stream Content, string FileName);

/// <summary>Tải bản đã ký của lượt ký do tôi yêu cầu.</summary>
[AllowAuthenticated]
public sealed record DownloadSignedFileQuery(Guid Id) : IQuery<SignedFileContent>;

internal sealed class SigningHandlers(IPlatformDbContext db, ICurrentUser currentUser, IDigitalSigningService signing, IFileStore files) :
    ICommandHandler<StartFileSigningCommand, SigningRequestInfo>,
    IQueryHandler<GetMySigningRequestQuery, SigningRequestInfo>,
    IQueryHandler<ListMySigningRequestsQuery, IReadOnlyList<SigningRequestInfo>>,
    IQueryHandler<DownloadSignedFileQuery, SignedFileContent>
{
    public Task<Result<SigningRequestInfo>> Handle(StartFileSigningCommand command, CancellationToken cancellationToken) =>
        signing.StartAsync(new StartSigningRequest(SigningSources.Report, null, command.FileName, command.Pdf, command.SignerIdNumber,
            command.Description ?? Path.GetFileNameWithoutExtension(command.FileName)), cancellationToken);

    public async Task<Result<SigningRequestInfo>> Handle(GetMySigningRequestQuery query, CancellationToken cancellationToken) =>
        await Mine().FirstOrDefaultAsync(r => r.Id == query.Id, cancellationToken) is { } r ? r.ToInfo() : CommonErrors.NotFound(nameof(SigningRequest));

    public async Task<Result<IReadOnlyList<SigningRequestInfo>>> Handle(ListMySigningRequestsQuery query, CancellationToken cancellationToken) =>
        Result.Success<IReadOnlyList<SigningRequestInfo>>((await Mine().OrderByDescending(r => r.CreatedAt).Take(200).ToListAsync(cancellationToken))
            .Select(r => r.ToInfo()).ToList());

    public async Task<Result<SignedFileContent>> Handle(DownloadSignedFileQuery query, CancellationToken cancellationToken)
    {
        var request = await Mine().FirstOrDefaultAsync(r => r.Id == query.Id, cancellationToken);
        if (request?.OutputFileKey is null) return CommonErrors.NotFound(nameof(SigningRequest));
        var stream = await files.OpenReadAsync(request.OutputFileKey, cancellationToken);
        if (stream is null) return CommonErrors.NotFound(nameof(SigningRequest));
        db.RecordAccess("Signing_Request", request.Id, "Download", new { fileName = request.FileName });
        await db.SaveChangesAsync(cancellationToken);
        return new SignedFileContent(stream, SignedName(request.FileName));
    }

    internal static string SignedName(string fileName) => $"{Path.GetFileNameWithoutExtension(fileName)}-da-ky.pdf";

    private IQueryable<SigningRequest> Mine() => db.SigningRequests.AsNoTracking().Where(r => r.CreatedByUserId == currentUser.UserId);
}

/// <param name="Enabled">Đã cấu hình ký số (giả lập hoặc thật).</param>
/// <param name="Simulated">Chế độ giả lập – chữ ký KHÔNG có giá trị pháp lý.</param>
/// <param name="SignerIdNumber">Số định danh người ký của CHÍNH người gọi (số CCCD trên hồ sơ của họ) – giao diện điền sẵn, không sửa được; null = không ký được.</param>
public sealed record SigningAvailabilityDto(bool Enabled, bool Simulated, string? SignerIdNumber = null);

/// <summary>Giao diện hiện nút ký số khi đã cấu hình.</summary>
[AllowAuthenticated]
public sealed record GetSigningAvailabilityQuery : IQuery<SigningAvailabilityDto>;

internal sealed class SigningAvailabilityHandler(IOptions<SmartCaOptions> options, ISignerIdentity signerIdentity)
    : IQueryHandler<GetSigningAvailabilityQuery, SigningAvailabilityDto>
{
    public async Task<Result<SigningAvailabilityDto>> Handle(GetSigningAvailabilityQuery query, CancellationToken cancellationToken) =>
        new SigningAvailabilityDto(options.Value.Enabled, options.Value.Mode.Equals("Fake", StringComparison.OrdinalIgnoreCase),
            options.Value.Enabled ? await signerIdentity.OwnIdentityNumberAsync(cancellationToken) : null);
}
