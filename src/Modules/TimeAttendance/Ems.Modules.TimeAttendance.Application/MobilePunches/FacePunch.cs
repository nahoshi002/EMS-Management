using System.Globalization;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Files;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Settings;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Security.Contracts;
using Ems.Modules.TimeAttendance.Domain;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.TimeAttendance.Application.MobilePunches;

// Chấm công kèm kiểm tra khuôn mặt (kế hoạch bước 5, chủ dự án chốt 2026-12-06) – quy tắc ở Domain/FacePunches.cs.

/// <summary>Phân tích một ảnh: đúng một khuôn mặt rõ → vector đặc trưng + góc quay đầu. Cài đặt ở hạ tầng (OpenCV YuNet + SFace, chạy trên máy chủ EMS).</summary>
public interface IFaceAnalyzer
{
    /// <summary>Đã nạp được mô hình (thiếu tệp mô hình → false, chức năng báo lỗi rõ ràng thay vì đoán).</summary>
    bool Available { get; }

    FaceImageResult Analyze(byte[] image);
}

/// <summary>Khóa cấu hình trên màn Cấu hình hệ thống (nhóm "Chấm công khuôn mặt").</summary>
public static class FacePunchSettings
{
    public const string Enabled = "Attendance:FacePunch:Enabled";
    public const string ThresholdPermille = "Attendance:FacePunch:ThresholdPermille";
    public const string RequireChallenge = "Attendance:FacePunch:RequireChallenge";

    /// <summary>Bật = lượt ngoài vùng / vị trí giả lập / không vị trí được ghi và chờ duyệt (KT-05 2026-11-14); tắt (mặc định từ 2026-12-11) = bị chặn.</summary>
    public const string AllowOutsideZone = "Attendance:MobilePunch:AllowOutsideZone";

    /// <summary>Ảnh tối đa 4 MB mỗi tấm (app đã nén trước khi gửi).</summary>
    public const int MaxImageBytes = 4 * 1024 * 1024;
}

/// <summary>Cấu hình đang áp dụng (đọc mỗi lần – sửa trên màn hình có hiệu lực ngay).</summary>
public sealed class FacePunchConfig(ISettingsReloader settings)
{
    public bool Enabled => bool.TryParse(settings.Current(FacePunchSettings.Enabled), out var on) && on;

    public bool AllowOutsideZone => bool.TryParse(settings.Current(FacePunchSettings.AllowOutsideZone), out var on) && on;

    public bool RequireChallenge => !bool.TryParse(settings.Current(FacePunchSettings.RequireChallenge), out var on) || on;

    public double Threshold => int.TryParse(settings.Current(FacePunchSettings.ThresholdPermille), NumberStyles.Integer, CultureInfo.InvariantCulture, out var p)
        ? Math.Clamp(p, 100, 900) / 1000.0
        : FaceRules.DefaultThreshold;
}

/// <summary>Ảnh khuôn mặt gửi kèm lượt chấm: ảnh nhìn thẳng + ảnh quay đầu theo mã thử thách.</summary>
public sealed record FacePunchInput(string? Nonce, byte[] Front, byte[]? Turn);

/// <param name="Consented">Đã đồng ý xử lý dữ liệu sinh trắc (bản đồng ý còn hiệu lực, cùng phiên bản văn bản hiện hành).</param>
/// <param name="ProfileStatus">Mẫu gần nhất: Pending / Active / Rejected / Revoked; null = chưa đăng ký.</param>
/// <param name="HasActiveProfile">Có mẫu đang dùng (mẫu mới chờ duyệt không làm mất mẫu cũ).</param>
public sealed record MyFaceStatusDto(bool Enabled, bool RequireChallenge, bool AnalyzerAvailable, bool Consented, string ConsentTextVersion,
    string? ProfileStatus, string? ProfileNote, bool HasActiveProfile);

public sealed record FaceChallengeView(string Nonce, string Direction, DateTimeOffset ExpiresAt);

public sealed record FaceProfileListItemDto(Guid Id, Guid EmployeeId, string EmployeeCode, string EmployeeName, string Status, decimal Quality,
    DateTimeOffset CreatedAt, DateTimeOffset? DecidedAt, string? DecisionNote, string RowVersion) : Ems.SharedKernel.Contracts.IVersionedDto;

public sealed record FaceImageFile(Stream Content, string ContentType);

[RequirePermission(TimePermissions.MobilePunchUse)]
public sealed record GetMyFaceStatusQuery : IQuery<MyFaceStatusDto>;

[RequirePermission(TimePermissions.MobilePunchUse)]
public sealed record GiveBiometricConsentCommand(string TextVersion, string? DeviceInfo) : ICommand<MyFaceStatusDto>;

/// <summary>Rút đồng ý: mẫu đang dùng/chờ duyệt bị thu hồi; lần chấm sau → chưa đăng ký mặt (chờ duyệt).</summary>
[RequirePermission(TimePermissions.MobilePunchUse)]
public sealed record WithdrawBiometricConsentCommand(string? DeviceInfo) : ICommand<MyFaceStatusDto>;

[RequirePermission(TimePermissions.MobilePunchUse)]
public sealed record IssueFaceChallengeCommand(FaceChallengePurpose Purpose) : ICommand<FaceChallengeView>;

/// <summary>Đăng ký mẫu: ảnh nhìn thẳng, ảnh quay đầu theo thử thách, ảnh nhìn thẳng lần hai.</summary>
[RequirePermission(TimePermissions.MobilePunchUse)]
public sealed record EnrollFaceCommand(string Nonce, byte[] Front, byte[] Turn, byte[] Front2) : ICommand<MyFaceStatusDto>;

[RequirePermission(TimePermissions.FaceManage)]
public sealed record ListFaceProfilesQuery(EmployeeFaceProfileStatus? Status) : IQuery<IReadOnlyList<FaceProfileListItemDto>>;

public enum FaceProfileDecision
{
    Approve,
    Reject,
    Revoke,
}

[RequirePermission(TimePermissions.FaceManage)]
public sealed record DecideFaceProfileCommand(Guid Id, byte[] RowVersion, FaceProfileDecision Decision, string? Note) : ICommand<FaceProfileListItemDto>;

/// <summary>Ảnh mẫu nhìn thẳng (dữ liệu sinh trắc) – mỗi lần xem ghi nhật ký.</summary>
[RequirePermission(TimePermissions.FaceManage)]
public sealed record GetFaceProfilePhotoQuery(Guid Id) : IQuery<FaceImageFile>;

/// <summary>Ảnh chụp lúc chấm của lượt chờ duyệt – chỉ người có quyền xem ảnh, trong phạm vi duyệt; mỗi lần xem ghi nhật ký.</summary>
[RequirePermission(TimePermissions.FaceViewSelfie)]
public sealed record GetMobilePunchSelfieQuery(Guid MobilePunchId) : IQuery<FaceImageFile>;

internal sealed class FaceHandlers(
    ITimeDbContext db,
    ICurrentUser currentUser,
    ISecurityModuleApi security,
    IHumanResourceModuleApi humanResource,
    TimeAccess access,
    TimeProvider clock,
    IFaceAnalyzer analyzer,
    IFileStore files,
    FacePunchConfig config) :
    IQueryHandler<GetMyFaceStatusQuery, MyFaceStatusDto>,
    ICommandHandler<GiveBiometricConsentCommand, MyFaceStatusDto>,
    ICommandHandler<WithdrawBiometricConsentCommand, MyFaceStatusDto>,
    ICommandHandler<IssueFaceChallengeCommand, FaceChallengeView>,
    ICommandHandler<EnrollFaceCommand, MyFaceStatusDto>,
    IQueryHandler<ListFaceProfilesQuery, IReadOnlyList<FaceProfileListItemDto>>,
    ICommandHandler<DecideFaceProfileCommand, FaceProfileListItemDto>,
    IQueryHandler<GetFaceProfilePhotoQuery, FaceImageFile>,
    IQueryHandler<GetMobilePunchSelfieQuery, FaceImageFile>
{
    public async Task<Result<MyFaceStatusDto>> Handle(GetMyFaceStatusQuery query, CancellationToken cancellationToken) =>
        await MeAsync(cancellationToken) is { } employeeId ? await StatusAsync(employeeId, cancellationToken) : MobilePunchErrors.NoEmployee;

    public async Task<Result<MyFaceStatusDto>> Handle(GiveBiometricConsentCommand command, CancellationToken cancellationToken)
    {
        if (await MeAsync(cancellationToken) is not { } employeeId) return MobilePunchErrors.NoEmployee;
        if (command.TextVersion != BiometricConsent.CurrentTextVersion) return FaceErrors.NotConsented; // app hiển thị văn bản cũ → tải lại
        db.BiometricConsents.Add(BiometricConsent.Record(currentUser.CompanyId, employeeId, BiometricConsentAction.Given, command.TextVersion,
            clock.GetUtcNow(), command.DeviceInfo));
        await db.SaveChangesAsync(cancellationToken);
        return await StatusAsync(employeeId, cancellationToken);
    }

    public async Task<Result<MyFaceStatusDto>> Handle(WithdrawBiometricConsentCommand command, CancellationToken cancellationToken)
    {
        if (await MeAsync(cancellationToken) is not { } employeeId) return MobilePunchErrors.NoEmployee;
        var now = clock.GetUtcNow();
        db.BiometricConsents.Add(BiometricConsent.Record(currentUser.CompanyId, employeeId, BiometricConsentAction.Withdrawn,
            BiometricConsent.CurrentTextVersion, now, command.DeviceInfo));
        var live = await db.EmployeeFaceProfiles
            .Where(p => p.EmployeeId == employeeId && (p.Status == EmployeeFaceProfileStatus.Active || p.Status == EmployeeFaceProfileStatus.Pending))
            .ToListAsync(cancellationToken);
        foreach (var p in live) p.Revoke(currentUser.UserId, now, Texts.T("Nhân viên rút đồng ý xử lý dữ liệu khuôn mặt."));
        await db.SaveChangesAsync(cancellationToken);
        return await StatusAsync(employeeId, cancellationToken);
    }

    public async Task<Result<FaceChallengeView>> Handle(IssueFaceChallengeCommand command, CancellationToken cancellationToken)
    {
        if (await MeAsync(cancellationToken) is not { } employeeId) return MobilePunchErrors.NoEmployee;
        var challenge = FaceChallenge.Issue(currentUser.CompanyId, employeeId, command.Purpose, clock.GetUtcNow());
        db.FaceChallenges.Add(challenge);
        await db.SaveChangesAsync(cancellationToken);
        return new FaceChallengeView(challenge.Nonce, challenge.Direction, challenge.ExpiresAt);
    }

    public async Task<Result<MyFaceStatusDto>> Handle(EnrollFaceCommand command, CancellationToken cancellationToken)
    {
        if (await MeAsync(cancellationToken) is not { } employeeId) return MobilePunchErrors.NoEmployee;
        if (!await ConsentedAsync(employeeId, cancellationToken)) return FaceErrors.NotConsented; // F7
        if (!analyzer.Available) return FaceErrors.AnalyzerUnavailable;
        var challenge = await db.FaceChallenges.FirstOrDefaultAsync(c => c.Nonce == command.Nonce, cancellationToken);
        if (challenge is null) return FaceErrors.ChallengeInvalid;
        var used = challenge.Use(employeeId, FaceChallengePurpose.Enroll, clock.GetUtcNow());
        if (used.IsFailure)
        {
            await db.SaveChangesAsync(cancellationToken);
            return used.Error;
        }

        // Xử lý ảnh cục bộ (không gọi hệ thống ngoài) trước khi ghi.
        var front = analyzer.Analyze(command.Front);
        var turn = analyzer.Analyze(command.Turn);
        var front2 = analyzer.Analyze(command.Front2);
        // F8: đủ ba khuôn mặt, ảnh 1/3 nhìn thẳng, ảnh 2 quay đúng hướng, cùng một người.
        if (!front.IsOk || !turn.IsOk || !front2.IsOk || !FaceRules.IsFront(front2.Face!)
            || !FaceRules.PassesChallenge(front.Face!, turn, challenge.Direction, required: true))
        {
            await db.SaveChangesAsync(cancellationToken); // mã thử thách đã dùng
            return FaceErrors.EnrollImages;
        }
        var same = FaceRules.Cosine(front.Face!.Embedding, front2.Face!.Embedding);
        if (same < config.Threshold)
        {
            await db.SaveChangesAsync(cancellationToken);
            return FaceErrors.EnrollImages;
        }

        var photo = await files.PutAsync(currentUser.CompanyId, new MemoryStream(command.Front), cancellationToken);
        var quality = Math.Min(same, FaceRules.Cosine(front.Face.Embedding, turn.Face!.Embedding));
        db.EmployeeFaceProfiles.Add(EmployeeFaceProfile.Enroll(currentUser.CompanyId, employeeId, [front.Face.Embedding, front2.Face.Embedding],
            photo.StorageKey, quality));
        await db.SaveChangesAsync(cancellationToken);
        return await StatusAsync(employeeId, cancellationToken);
    }

    public async Task<Result<IReadOnlyList<FaceProfileListItemDto>>> Handle(ListFaceProfilesQuery query, CancellationToken cancellationToken)
    {
        var scope = await access.EmployeesAsync(TimePermissions.FaceManage, cancellationToken);
        var rows = await db.EmployeeFaceProfiles.AsNoTracking()
            .Where(p => scope == null || scope.Contains(p.EmployeeId))
            .Where(p => query.Status == null || p.Status == query.Status)
            .OrderByDescending(p => p.CreatedAt).Take(500).ToListAsync(cancellationToken);
        return Result.Success(await ItemsAsync(rows, cancellationToken));
    }

    public async Task<Result<FaceProfileListItemDto>> Handle(DecideFaceProfileCommand command, CancellationToken cancellationToken)
    {
        var profile = await db.EmployeeFaceProfiles.FirstOrDefaultAsync(p => p.Id == command.Id, cancellationToken);
        if (profile is null || !await access.CanAccessAsync(TimePermissions.FaceManage, profile.EmployeeId, cancellationToken))
            return CommonErrors.NotFound(nameof(EmployeeFaceProfile));
        if (await MeAsync(cancellationToken) == profile.EmployeeId) return FaceErrors.SelfDecision;
        var version = db.CheckAndTrackVersion(profile, command.RowVersion);
        if (version.IsFailure) return version.Error;
        var now = clock.GetUtcNow();
        switch (command.Decision)
        {
            case FaceProfileDecision.Approve:
                profile.Approve(currentUser.UserId, now);
                // Mẫu mới thay mẫu đang dùng của cùng nhân viên.
                var previous = await db.EmployeeFaceProfiles
                    .Where(p => p.EmployeeId == profile.EmployeeId && p.Id != profile.Id && p.Status == EmployeeFaceProfileStatus.Active)
                    .ToListAsync(cancellationToken);
                foreach (var p in previous) p.Revoke(currentUser.UserId, now, Texts.T("Thay bằng mẫu khuôn mặt mới được duyệt."));
                break;
            case FaceProfileDecision.Reject:
                profile.Reject(currentUser.UserId, now, command.Note ?? string.Empty);
                break;
            default:
                profile.Revoke(currentUser.UserId, now, command.Note ?? string.Empty);
                break;
        }
        await db.SaveChangesAsync(cancellationToken);
        return (await ItemsAsync([profile], cancellationToken))[0];
    }

    public async Task<Result<FaceImageFile>> Handle(GetFaceProfilePhotoQuery query, CancellationToken cancellationToken)
    {
        var profile = await db.EmployeeFaceProfiles.AsNoTracking().FirstOrDefaultAsync(p => p.Id == query.Id, cancellationToken);
        if (profile is null || !await access.CanAccessAsync(TimePermissions.FaceManage, profile.EmployeeId, cancellationToken))
            return CommonErrors.NotFound(nameof(EmployeeFaceProfile));
        return await OpenAsync(profile.PhotoKey, "Employee_Face_Profile", profile.Id, "View_Face_Photo", cancellationToken);
    }

    public async Task<Result<FaceImageFile>> Handle(GetMobilePunchSelfieQuery query, CancellationToken cancellationToken)
    {
        var punch = await db.MobilePunches.AsNoTracking().FirstOrDefaultAsync(p => p.Id == query.MobilePunchId, cancellationToken);
        if (punch is null || !await access.CanAccessAsync(TimePermissions.MobilePunchReview, punch.EmployeeId, cancellationToken))
            return CommonErrors.NotFound(nameof(MobilePunch));
        var face = await db.MobilePunchFaces.AsNoTracking().FirstOrDefaultAsync(f => f.MobilePunchId == punch.Id, cancellationToken);
        if (face?.SelfieKey is not { } key) return FaceErrors.NoSelfie;
        return await OpenAsync(key, "Mobile_Punch", punch.Id, "View_Face_Selfie", cancellationToken);
    }

    // ---------- dùng chung ----------

    private Task<Guid?> MeAsync(CancellationToken cancellationToken) => security.GetLinkedEmployeeIdAsync(currentUser.UserId, cancellationToken);

    private async Task<bool> ConsentedAsync(Guid employeeId, CancellationToken cancellationToken)
    {
        var last = await db.BiometricConsents.AsNoTracking().Where(c => c.EmployeeId == employeeId)
            .OrderByDescending(c => c.At).ThenByDescending(c => c.CreatedAt).FirstOrDefaultAsync(cancellationToken);
        return last is { Action: BiometricConsentAction.Given } && last.TextVersion == BiometricConsent.CurrentTextVersion;
    }

    private async Task<MyFaceStatusDto> StatusAsync(Guid employeeId, CancellationToken cancellationToken)
    {
        var profiles = await db.EmployeeFaceProfiles.AsNoTracking().Where(p => p.EmployeeId == employeeId)
            .OrderByDescending(p => p.CreatedAt).Take(5).ToListAsync(cancellationToken);
        var latest = profiles.FirstOrDefault();
        return new MyFaceStatusDto(config.Enabled, config.RequireChallenge, analyzer.Available, await ConsentedAsync(employeeId, cancellationToken),
            BiometricConsent.CurrentTextVersion, latest?.Status.ToString(), latest?.DecisionNote, profiles.Any(p => p.IsActive));
    }

    private async Task<IReadOnlyList<FaceProfileListItemDto>> ItemsAsync(IReadOnlyList<EmployeeFaceProfile> rows, CancellationToken cancellationToken)
    {
        var people = (await humanResource.GetEmployeeContactsAsync(rows.Select(r => r.EmployeeId).Distinct().ToList(), clock.GetLocalToday(), cancellationToken))
            .ToDictionary(c => c.EmployeeId);
        return rows.Select(r => new FaceProfileListItemDto(r.Id, r.EmployeeId, people.GetValueOrDefault(r.EmployeeId)?.Code ?? "",
            people.GetValueOrDefault(r.EmployeeId)?.Name ?? "", r.Status.ToString(), r.Quality, r.CreatedAt, r.DecidedAt, r.DecisionNote,
            Convert.ToBase64String(r.RowVersion))).ToList();
    }

    /// <summary>Mở ảnh sinh trắc và ghi nhật ký xem (FR-SYS-007; chốt 2026-12-06: mỗi lần xem ảnh ghi nhật ký).</summary>
    private async Task<Result<FaceImageFile>> OpenAsync(string key, string resource, Guid id, string action, CancellationToken cancellationToken)
    {
        var stream = await files.OpenReadAsync(key, cancellationToken);
        if (stream is null) return FaceErrors.NoSelfie;
        db.RecordAccess(resource, id, action);
        await db.SaveChangesAsync(cancellationToken);
        return new FaceImageFile(stream, "image/jpeg");
    }
}
