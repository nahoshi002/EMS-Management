using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Security.Contracts;
using Ems.Modules.TimeAttendance.Contracts;
using Ems.Modules.TimeAttendance.Domain;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.TimeAttendance.Application.MobilePunches;

// KT-05 / GĐ 7 – chốt 2026-11-14: chấm công bằng app di động có định vị GPS (quy tắc ở Domain/MobilePunches.cs).

[RequirePermission(TimePermissions.GeofenceRead)]
public sealed record ListGeofencesQuery(bool IncludeInactive) : IQuery<IReadOnlyList<AttendanceGeofenceDto>>;

[RequirePermission(TimePermissions.GeofenceManage)]
public sealed record CreateGeofenceCommand(string Code, string Name, decimal Latitude, decimal Longitude, int? RadiusMeters, Guid? DepartmentId)
    : ICommand<AttendanceGeofenceDto>;

[RequirePermission(TimePermissions.GeofenceManage)]
public sealed record UpdateGeofenceCommand(Guid Id, byte[] RowVersion, string Name, decimal Latitude, decimal Longitude, int? RadiusMeters, Guid? DepartmentId)
    : ICommand<AttendanceGeofenceDto>;

[RequirePermission(TimePermissions.GeofenceManage)]
public sealed record SetGeofenceActiveCommand(Guid Id, byte[] RowVersion, bool Active) : ICommand<AttendanceGeofenceDto>;

/// <summary>Nhân viên chấm công trên app (chính mình, thời điểm = lúc máy chủ nhận).</summary>
[RequirePermission(TimePermissions.MobilePunchUse)]
/// <param name="Face">Ảnh khuôn mặt (2026-12-06) – bắt buộc khi chức năng "Chấm công bằng khuôn mặt" đang bật.</param>
public sealed record RecordMobilePunchCommand(string ClientEventId, DateTimeOffset? ClientTime, decimal? Latitude, decimal? Longitude, int? AccuracyMeters,
    bool IsMocked, string? DeviceInfo, FacePunchInput? Face = null) : ICommand<MobilePunchViewDto>;

/// <summary>Vùng đang dùng để app vẽ bản đồ khi chấm công (cùng quyền với gửi lượt chấm).</summary>
[RequirePermission(TimePermissions.MobilePunchUse)]
public sealed record ListMyGeofencesQuery : IQuery<IReadOnlyList<MyGeofenceDto>>;

/// <summary>Lượt chấm điện thoại của chính mình theo khoảng ngày (mặc định 7 ngày gần nhất).</summary>
[RequirePermission(TimePermissions.MobilePunchUse)]
public sealed record ListMyMobilePunchesQuery(DateOnly? From, DateOnly? To) : IQuery<IReadOnlyList<MobilePunchViewDto>>;

/// <summary>Lượt chấm điện thoại của nhân viên trong phạm vi (quản lý); <paramref name="PendingOnly"/> = chỉ lượt chờ duyệt.</summary>
[RequirePermission(TimePermissions.MobilePunchReview)]
public sealed record ListMobilePunchesQuery(bool PendingOnly, DateOnly? From, DateOnly? To, Guid? EmployeeId) : IQuery<IReadOnlyList<MobilePunchViewDto>>;

[RequirePermission(TimePermissions.MobilePunchReview)]
public sealed record ReviewMobilePunchCommand(Guid Id, byte[] RowVersion, bool Approve, string? Note) : ICommand<MobilePunchViewDto>;

internal sealed class CreateGeofenceValidator : AbstractValidator<CreateGeofenceCommand>
{
    public CreateGeofenceValidator()
    {
        RuleFor(x => x.Code).RequiredText(50);
        RuleFor(x => x.Name).RequiredText(200);
    }
}

internal sealed class UpdateGeofenceValidator : AbstractValidator<UpdateGeofenceCommand>
{
    public UpdateGeofenceValidator() => RuleFor(x => x.Name).RequiredText(200);
}

internal sealed class RecordMobilePunchValidator : AbstractValidator<RecordMobilePunchCommand>
{
    public RecordMobilePunchValidator()
    {
        RuleFor(x => x.ClientEventId).RequiredText(100);
        RuleFor(x => x).Must(x => (x.Latitude is null) == (x.Longitude is null)).WithName("latitude").WithMessage(_ => Texts.T("Gửi đủ cả vĩ độ và kinh độ."));
        RuleFor(x => x.DeviceInfo).MaximumLength(200);
    }
}

internal sealed class GeofenceHandlers(ITimeDbContext db, ICurrentUser currentUser) :
    IQueryHandler<ListGeofencesQuery, IReadOnlyList<AttendanceGeofenceDto>>,
    IQueryHandler<ListMyGeofencesQuery, IReadOnlyList<MyGeofenceDto>>,
    ICommandHandler<CreateGeofenceCommand, AttendanceGeofenceDto>,
    ICommandHandler<UpdateGeofenceCommand, AttendanceGeofenceDto>,
    ICommandHandler<SetGeofenceActiveCommand, AttendanceGeofenceDto>
{
    public async Task<Result<IReadOnlyList<AttendanceGeofenceDto>>> Handle(ListGeofencesQuery query, CancellationToken cancellationToken) =>
        await db.AttendanceGeofences.AsNoTracking().Where(z => query.IncludeInactive || z.Status == AttendanceGeofenceStatus.Active)
            .OrderBy(z => z.Code).Select(AttendanceGeofenceMappings.Projection).ToListAsync(cancellationToken);

    public async Task<Result<IReadOnlyList<MyGeofenceDto>>> Handle(ListMyGeofencesQuery query, CancellationToken cancellationToken) =>
        await db.AttendanceGeofences.AsNoTracking().Where(z => z.Status == AttendanceGeofenceStatus.Active)
            .OrderBy(z => z.Code).Select(z => new MyGeofenceDto(z.Id, z.Name, z.Latitude, z.Longitude, z.RadiusMeters)).ToListAsync(cancellationToken);

    public async Task<Result<AttendanceGeofenceDto>> Handle(CreateGeofenceCommand command, CancellationToken cancellationToken)
    {
        var code = command.Code.Trim();
        if (await db.AttendanceGeofences.AnyAsync(z => z.Code == code, cancellationToken)) return MobilePunchErrors.GeofenceCodeExists;
        var zone = AttendanceGeofence.Create(currentUser.CompanyId, code, command.Name, command.Latitude, command.Longitude,
            command.RadiusMeters ?? AttendanceGeofence.DefaultRadiusMeters, command.DepartmentId);
        db.AttendanceGeofences.Add(zone);
        await db.SaveChangesAsync(cancellationToken);
        return zone.ToDto();
    }

    public async Task<Result<AttendanceGeofenceDto>> Handle(UpdateGeofenceCommand command, CancellationToken cancellationToken)
    {
        var zone = await db.AttendanceGeofences.FirstOrDefaultAsync(z => z.Id == command.Id, cancellationToken);
        if (zone is null) return CommonErrors.NotFound(nameof(AttendanceGeofence));
        var version = db.CheckAndTrackVersion(zone, command.RowVersion);
        if (version.IsFailure) return version.Error;
        zone.Update(command.Name, command.Latitude, command.Longitude, command.RadiusMeters ?? zone.RadiusMeters, command.DepartmentId);
        await db.SaveChangesAsync(cancellationToken);
        return zone.ToDto();
    }

    public async Task<Result<AttendanceGeofenceDto>> Handle(SetGeofenceActiveCommand command, CancellationToken cancellationToken)
    {
        var zone = await db.AttendanceGeofences.FirstOrDefaultAsync(z => z.Id == command.Id, cancellationToken);
        if (zone is null) return CommonErrors.NotFound(nameof(AttendanceGeofence));
        var version = db.CheckAndTrackVersion(zone, command.RowVersion);
        if (version.IsFailure) return version.Error;
        zone.SetActive(command.Active);
        await db.SaveChangesAsync(cancellationToken);
        return zone.ToDto();
    }
}

internal sealed class MobilePunchHandlers(
    ITimeDbContext db,
    ICurrentUser currentUser,
    ISecurityModuleApi security,
    IHumanResourceModuleApi humanResource,
    TimeAccess access,
    TimeProvider clock,
    FacePunchConfig faceConfig,
    IFaceAnalyzer analyzer,
    Ems.BuildingBlocks.Application.Files.IFileStore files) :
    ICommandHandler<RecordMobilePunchCommand, MobilePunchViewDto>,
    IQueryHandler<ListMyMobilePunchesQuery, IReadOnlyList<MobilePunchViewDto>>,
    IQueryHandler<ListMobilePunchesQuery, IReadOnlyList<MobilePunchViewDto>>,
    ICommandHandler<ReviewMobilePunchCommand, MobilePunchViewDto>
{
    public async Task<Result<MobilePunchViewDto>> Handle(RecordMobilePunchCommand command, CancellationToken cancellationToken)
    {
        if (await security.GetLinkedEmployeeIdAsync(currentUser.UserId, cancellationToken) is not { } employeeId) return MobilePunchErrors.NoEmployee;
        var eventId = command.ClientEventId.Trim();

        // App gửi lại cùng lượt (mất mạng giữa chừng) → trả lượt đã có, không tạo lượt thứ hai (BR-INT-01).
        var prior = await db.MobilePunches.FirstOrDefaultAsync(p => p.ClientEventId == eventId, cancellationToken);
        if (prior is not null)
            return prior.SameEmployee(employeeId) ? await ViewAsync(prior, cancellationToken) : MobilePunchErrors.ClientEventReused;

        // Vị trí trước: đúng vùng → nhận ngay; ngoài vùng / giả lập / không vị trí / chưa có vùng → chặn khi công tắc tắt (2026-12-11),
        // bật thì ghi và chờ duyệt như KT-05 (2026-11-14). Kiểm trước khuôn mặt để không so khớp ảnh vô ích.
        var zones = await db.AttendanceGeofences.AsNoTracking().Where(z => z.Status == AttendanceGeofenceStatus.Active).ToListAsync(cancellationToken);
        var location = new PunchLocation(command.Latitude, command.Longitude, command.AccuracyMeters, command.IsMocked);
        var match = GeofenceMatch.Evaluate(location, zones);
        if (match.ReviewReason is not null && !faceConfig.AllowOutsideZone) return MobilePunchErrors.OutsideZoneBlocked(match);

        // Chấm công khuôn mặt (2026-12-06): khi bật, mọi lượt phải kèm ảnh (F6); so khớp chạy cục bộ trên máy chủ TRƯỚC khi ghi.
        (MobilePunchFaceResult Result, double? Score)? face = null;
        if (faceConfig.Enabled)
        {
            if (command.Face is not { Front.Length: > 0 } input) return FaceErrors.FaceRequired;
            if (!analyzer.Available) return FaceErrors.AnalyzerUnavailable;
            face = await EvaluateFaceAsync(employeeId, input, cancellationToken);
        }

        var punch = MobilePunch.Record(currentUser.CompanyId, employeeId, eventId, clock.GetUtcNow(), command.ClientTime, location, match, command.DeviceInfo);
        db.MobilePunches.Add(punch);
        if (face is { } f)
        {
            // Không khớp / chưa đăng ký / không qua thử thách → chờ duyệt (không chặn), giữ ảnh làm bằng chứng; khớp → chỉ lưu điểm.
            string? selfie = null;
            if (FaceReviewReasons.Of(f.Result) is { } reason)
            {
                punch.FlagForReview(reason);
                selfie = (await files.PutAsync(currentUser.CompanyId, new MemoryStream(command.Face!.Front), cancellationToken)).StorageKey;
            }
            db.MobilePunchFaces.Add(MobilePunchFace.Record(currentUser.CompanyId, punch.Id, f.Result, f.Score, selfie));
        }
        if (!punch.IsPending) AddRaw(punch);
        await db.SaveChangesAsync(cancellationToken);
        return await ViewAsync(punch, cancellationToken);
    }

    public async Task<Result<IReadOnlyList<MobilePunchViewDto>>> Handle(ListMyMobilePunchesQuery query, CancellationToken cancellationToken)
    {
        if (await security.GetLinkedEmployeeIdAsync(currentUser.UserId, cancellationToken) is not { } employeeId) return MobilePunchErrors.NoEmployee;
        var (from, to) = Range(query.From, query.To);
        var items = await db.MobilePunches.AsNoTracking().Where(p => p.EmployeeId == employeeId && p.OccurredAt >= from && p.OccurredAt < to)
            .OrderByDescending(p => p.OccurredAt).Take(500).ToListAsync(cancellationToken);
        return await ViewsAsync(items, cancellationToken);
    }

    public async Task<Result<IReadOnlyList<MobilePunchViewDto>>> Handle(ListMobilePunchesQuery query, CancellationToken cancellationToken)
    {
        var scope = await access.EmployeesAsync(TimePermissions.MobilePunchReview, cancellationToken);
        var q = db.MobilePunches.AsNoTracking().Where(p => scope == null || scope.Contains(p.EmployeeId));
        if (query.EmployeeId is { } employee) q = q.Where(p => p.EmployeeId == employee);
        if (query.PendingOnly) q = q.Where(p => p.Status == MobilePunchStatus.Pending_Review); // chờ duyệt: không giới hạn ngày
        else
        {
            var (from, to) = Range(query.From, query.To);
            q = q.Where(p => p.OccurredAt >= from && p.OccurredAt < to);
        }
        var items = await q.OrderByDescending(p => p.OccurredAt).Take(1000).ToListAsync(cancellationToken);
        return await ViewsAsync(items, cancellationToken);
    }

    public async Task<Result<MobilePunchViewDto>> Handle(ReviewMobilePunchCommand command, CancellationToken cancellationToken)
    {
        var punch = await db.MobilePunches.FirstOrDefaultAsync(p => p.Id == command.Id, cancellationToken);
        if (punch is null || !await access.CanAccessAsync(TimePermissions.MobilePunchReview, punch.EmployeeId, cancellationToken))
            return CommonErrors.NotFound(nameof(MobilePunch));
        // BR-WF-01: người lập (người chấm) không tự duyệt lượt của chính mình.
        if (await security.GetLinkedEmployeeIdAsync(currentUser.UserId, cancellationToken) == punch.EmployeeId) return MobilePunchErrors.SelfReview;
        var version = db.CheckAndTrackVersion(punch, command.RowVersion);
        if (version.IsFailure) return version.Error;
        var now = clock.GetUtcNow();
        if (command.Approve)
        {
            punch.Approve(currentUser.UserId, now, command.Note);
            AddRaw(punch);
        }
        else punch.Reject(currentUser.UserId, now, command.Note ?? string.Empty);
        await db.SaveChangesAsync(cancellationToken);
        return await ViewAsync(punch, cancellationToken);
    }

    /// <summary>
    /// Kết quả khuôn mặt (Domain/FaceRules.Evaluate): mẫu đang dùng của nhân viên; mã thử thách hợp lệ (dùng một lần, mục đích chấm công) mới có hướng
    /// quay đầu – mã sai/hết hạn/dùng lại → không qua thử thách (Liveness_Failed), lượt vẫn được ghi để duyệt (F4).
    /// </summary>
    private async Task<(MobilePunchFaceResult Result, double? Score)> EvaluateFaceAsync(Guid employeeId, FacePunchInput input, CancellationToken cancellationToken)
    {
        string? direction = null;
        if (!string.IsNullOrWhiteSpace(input.Nonce))
        {
            var challenge = await db.FaceChallenges.FirstOrDefaultAsync(c => c.Nonce == input.Nonce, cancellationToken);
            if (challenge is not null && challenge.Use(employeeId, FaceChallengePurpose.Punch, clock.GetUtcNow()).IsSuccess) direction = challenge.Direction;
        }
        var profile = await db.EmployeeFaceProfiles.AsNoTracking()
            .Where(p => p.EmployeeId == employeeId && p.Status == EmployeeFaceProfileStatus.Active)
            .OrderByDescending(p => p.DecidedAt).FirstOrDefaultAsync(cancellationToken);
        var front = analyzer.Analyze(input.Front);
        var turn = input.Turn is { Length: > 0 } t ? analyzer.Analyze(t) : null;
        return FaceRules.Evaluate(profile?.Vectors, front, turn, direction, faceConfig.RequireChallenge, faceConfig.Threshold);
    }

    /// <summary>Lượt gốc nguồn "Mobile", mã sự kiện = mã lượt của app; thời điểm = lúc máy chủ nhận lượt ban đầu.</summary>
    private void AddRaw(MobilePunch punch)
    {
        var raw = AttendanceRaw.Create(punch.CompanyId, punch.EmployeeId, MobilePunch.RawSource, punch.ClientEventId, punch.OccurredAt, null);
        db.AttendanceRaws.Add(raw);
        punch.LinkRaw(raw.Id);
    }

    /// <summary>Khoảng ngày theo giờ Việt Nam → [đầu ngày From, đầu ngày sau To) UTC; mặc định 7 ngày gần nhất, tối đa 93 ngày.</summary>
    private (DateTimeOffset From, DateTimeOffset To) Range(DateOnly? from, DateOnly? to)
    {
        var end = to ?? clock.GetLocalToday();
        var start = from ?? end.AddDays(-6);
        if (start > end) (start, end) = (end, start);
        if (end.DayNumber - start.DayNumber > 92) start = end.AddDays(-92);
        return (EmsTime.StartOfLocalDayUtc(start), EmsTime.StartOfLocalDayUtc(end.AddDays(1)));
    }

    private async Task<MobilePunchViewDto> ViewAsync(MobilePunch punch, CancellationToken cancellationToken) =>
        (await ViewsAsync([punch], cancellationToken))[0];

    private async Task<List<MobilePunchViewDto>> ViewsAsync(IReadOnlyList<MobilePunch> punches, CancellationToken cancellationToken)
    {
        var people = (await humanResource.GetEmployeeContactsAsync(punches.Select(p => p.EmployeeId).Distinct().ToList(), clock.GetLocalToday(),
            cancellationToken)).ToDictionary(c => c.EmployeeId);
        var zoneIds = punches.Where(p => p.AttendanceGeofenceId != null).Select(p => p.AttendanceGeofenceId!.Value).Distinct().ToList();
        var zones = await db.AttendanceGeofences.AsNoTracking().Where(z => zoneIds.Contains(z.Id)).ToDictionaryAsync(z => z.Id, z => z.Name, cancellationToken);
        var punchIds = punches.Select(p => p.Id).ToList();
        var faces = await db.MobilePunchFaces.AsNoTracking().Where(f => punchIds.Contains(f.MobilePunchId))
            .ToDictionaryAsync(f => f.MobilePunchId, f => new MobilePunchFaceInfo(f.Result.ToString(), f.Score, f.SelfieKey != null), cancellationToken);
        return punches.Select(p => new MobilePunchViewDto(p.ToDto(), people.GetValueOrDefault(p.EmployeeId)?.Code ?? "",
            people.GetValueOrDefault(p.EmployeeId)?.Name ?? "", p.AttendanceGeofenceId is { } z ? zones.GetValueOrDefault(z) : null,
            faces.GetValueOrDefault(p.Id))).ToList();
    }
}
