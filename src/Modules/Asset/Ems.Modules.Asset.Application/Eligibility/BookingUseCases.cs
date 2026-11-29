using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.Asset.Contracts;
using Ems.Modules.Asset.Domain;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Asset.Application.Eligibility;

// API-EQC-07, API-AST-07, API-AST-08 · FR-AST-008, FR-EQC-009, FR-EQC-010, BR-EQC-06, SQ06, UAT-X-001..008.

/// <summary>API-EQC-07: đánh giá tại khoảng [UseFrom, UseTo) – ghi nhật ký, không tạo lịch.</summary>
[RequirePermission(CertificatePermissions.Evaluate)]
public sealed record EvaluateEligibilityCommand(Guid EquipmentId, DateTimeOffset UseFrom, DateTimeOffset UseTo) : ICommand<EligibilityResultDto>;

/// <summary>Lịch sử đánh giá của thiết bị (bằng chứng và lý do – BR-EQC-06).</summary>
[RequirePermission(CertificatePermissions.Read)]
public sealed record ListEligibilityLogsQuery(Guid EquipmentId, PageRequest Page) : IQuery<PagedResult<EquipmentEligibilityLogDto>>;

/// <summary>API-AST-07: chỉ lưu lịch khi Eligible cho toàn khoảng; bị chặn → Booking null, nhật ký vẫn được ghi.</summary>
[RequirePermission(AssetPermissions.EquipmentBooking.Create)]
public sealed record CreateEquipmentBookingCommand(Guid EquipmentId, DateTimeOffset StartAt, DateTimeOffset EndAt) : ICommand<BookingDecisionDto>;

/// <summary>API-AST-08: kiểm tra lại tại lúc bắt đầu cho [bây giờ, End_At); không Eligible → lịch giữ Booked (UAT-X-006).</summary>
[RequirePermission(AssetPermissions.EquipmentBooking.Create)]
public sealed record StartEquipmentBookingCommand(Guid BookingId, byte[] RowVersion) : ICommand<BookingDecisionDto>;

[RequirePermission(AssetPermissions.EquipmentBooking.Create)]
public sealed record CompleteEquipmentBookingCommand(Guid BookingId, byte[] RowVersion) : ICommand<EquipmentBookingDto>;

[RequirePermission(AssetPermissions.EquipmentBooking.Create)]
public sealed record CancelEquipmentBookingCommand(Guid BookingId, byte[] RowVersion) : ICommand<EquipmentBookingDto>;

[RequirePermission(AssetPermissions.Equipment.Read)]
public sealed record ListEquipmentBookingsQuery(Guid EquipmentId, DateTimeOffset? From, DateTimeOffset? To) : IQuery<IReadOnlyList<EquipmentBookingDto>>;

/// <summary>App di động (KT-05): lịch đặt của chính mình chưa kết thúc (Booked/In_Use) và đã kết thúc trong 7 ngày qua, kèm mã/tên thiết bị.</summary>
[RequirePermission(AssetPermissions.EquipmentBooking.Create)]
public sealed record ListMyEquipmentBookingsQuery : IQuery<IReadOnlyList<MyEquipmentBookingDto>>;

internal sealed class EvaluateEligibilityValidator : AbstractValidator<EvaluateEligibilityCommand>
{
    public EvaluateEligibilityValidator()
    {
        RuleFor(x => x.EquipmentId).RequiredId();
        RuleFor(x => x.UseTo).GreaterThan(x => x.UseFrom).WithMessage(_ => Texts.T("Thời điểm kết thúc phải sau thời điểm bắt đầu (khoảng [đầu, cuối))."));
    }
}

internal sealed class CreateEquipmentBookingValidator : AbstractValidator<CreateEquipmentBookingCommand>
{
    public CreateEquipmentBookingValidator()
    {
        RuleFor(x => x.EquipmentId).RequiredId();
        RuleFor(x => x.EndAt).GreaterThan(x => x.StartAt).WithMessage(_ => Texts.T("Thời điểm kết thúc phải sau thời điểm bắt đầu (khoảng [đầu, cuối))."));
    }
}

internal sealed class EligibilityHandlers(IAssetDbContext db, AssetAccess access, EligibilityService eligibility) :
    ICommandHandler<EvaluateEligibilityCommand, EligibilityResultDto>,
    IQueryHandler<ListEligibilityLogsQuery, PagedResult<EquipmentEligibilityLogDto>>
{
    private static readonly SortMap<EquipmentEligibilityLog> Sort = new SortMap<EquipmentEligibilityLog>()
        .Add("evaluatedAt", l => l.EvaluatedAt).Add("useFrom", l => l.UseFrom).Default("-evaluatedAt");

    public async Task<Result<EligibilityResultDto>> Handle(EvaluateEligibilityCommand command, CancellationToken cancellationToken)
    {
        var equipment = await access.FindAsync(CertificatePermissions.Evaluate, command.EquipmentId, cancellationToken);
        if (equipment is null) return CommonErrors.NotFound(nameof(Equipment));

        var (log, evaluation) = await eligibility.EvaluateAsync(equipment, command.UseFrom, command.UseTo, null, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return EligibilityService.ToDto(log, evaluation);
    }

    public async Task<Result<PagedResult<EquipmentEligibilityLogDto>>> Handle(ListEligibilityLogsQuery query, CancellationToken cancellationToken)
    {
        if (!await access.CanSeeAsync(CertificatePermissions.Read, query.EquipmentId, cancellationToken)) return CommonErrors.NotFound(nameof(Equipment));
        return await db.EquipmentEligibilityLogs.AsNoTracking().Where(l => l.EquipmentId == query.EquipmentId)
            .ToPageAsync(query.Page, Sort, EquipmentEligibilityLogMappings.Projection, cancellationToken);
    }
}

internal sealed class BookingHandlers(
    IAssetDbContext db,
    ICurrentUser currentUser,
    IPermissionService permissions,
    AssetAccess access,
    EligibilityService eligibility,
    TimeProvider clock) :
    ICommandHandler<CreateEquipmentBookingCommand, BookingDecisionDto>,
    ICommandHandler<StartEquipmentBookingCommand, BookingDecisionDto>,
    ICommandHandler<CompleteEquipmentBookingCommand, EquipmentBookingDto>,
    ICommandHandler<CancelEquipmentBookingCommand, EquipmentBookingDto>,
    IQueryHandler<ListEquipmentBookingsQuery, IReadOnlyList<EquipmentBookingDto>>,
    IQueryHandler<ListMyEquipmentBookingsQuery, IReadOnlyList<MyEquipmentBookingDto>>
{
    public async Task<Result<IReadOnlyList<MyEquipmentBookingDto>>> Handle(ListMyEquipmentBookingsQuery query, CancellationToken cancellationToken)
    {
        var since = clock.GetUtcNow().AddDays(-7);
        var items = await db.EquipmentBookings.AsNoTracking().Where(b => b.RequestedByUserId == currentUser.UserId)
            .Where(b => b.Status == EquipmentBookingStatus.Booked || b.Status == EquipmentBookingStatus.In_Use || b.EndAt > since)
            .OrderBy(b => b.StartAt).Take(200).ToListAsync(cancellationToken);
        var ids = items.Select(b => b.EquipmentId).Distinct().ToList();
        var names = await db.Equipment.AsNoTracking().Where(e => ids.Contains(e.Id)).ToDictionaryAsync(e => e.Id, e => new { e.Code, e.Name }, cancellationToken);
        return items.Select(b => new MyEquipmentBookingDto(b.ToDto(), names.GetValueOrDefault(b.EquipmentId)?.Code ?? "", names.GetValueOrDefault(b.EquipmentId)?.Name ?? "")).ToList();
    }

    public async Task<Result<BookingDecisionDto>> Handle(CreateEquipmentBookingCommand command, CancellationToken cancellationToken)
    {
        var equipment = await access.FindAsync(AssetPermissions.EquipmentBooking.Create, command.EquipmentId, cancellationToken);
        if (equipment is null) return CommonErrors.NotFound(nameof(Equipment));
        if (command.EndAt <= clock.GetUtcNow()) return AssetErrors.BookingInPast;

        // Giả định kỹ thuật: một thiết bị không có hai lịch giữ chỗ trùng khoảng.
        if (await db.EquipmentBookings.AnyAsync(b => b.EquipmentId == equipment.Id
                                                     && (b.Status == EquipmentBookingStatus.Booked || b.Status == EquipmentBookingStatus.In_Use)
                                                     && b.StartAt < command.EndAt && command.StartAt < b.EndAt, cancellationToken))
            return AssetErrors.BookingOverlap;

        var booking = EquipmentBooking.Create(currentUser.CompanyId, equipment.Id, currentUser.UserId, command.StartAt, command.EndAt);
        var evaluation = await eligibility.EvaluateOnlyAsync(equipment, booking.StartAt, booking.EndAt, cancellationToken);

        if (evaluation.Result != EquipmentEligibilityLogResult.Eligible)
        {
            // SQ06 "Chặn giao dịch và giải thích": không lưu lịch, vẫn lưu căn cứ đánh giá.
            var blocked = eligibility.Record(equipment, booking.StartAt, booking.EndAt, null, evaluation);
            await db.SaveChangesAsync(cancellationToken);
            return new BookingDecisionDto(null, EligibilityService.ToDto(blocked, evaluation));
        }

        // Mã lịch có ngay sau Add (khóa Guid sinh phía ứng dụng – ADR-0003): nhật ký gắn đúng lịch trong cùng giao dịch.
        db.EquipmentBookings.Add(booking);
        var log = eligibility.Record(equipment, booking.StartAt, booking.EndAt, booking.Id, evaluation);
        db.LockForUpdate(equipment);
        await db.SaveChangesAsync(cancellationToken);
        return new BookingDecisionDto(booking.ToDto(), EligibilityService.ToDto(log, evaluation));
    }

    public async Task<Result<BookingDecisionDto>> Handle(StartEquipmentBookingCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.BookingId, command.RowVersion, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        var (booking, equipment) = loaded.Value;

        var now = clock.GetUtcNow();
        if (now >= booking.EndAt) return AssetErrors.BookingWindowOver;
        booking.EnsureCanStart();

        // BR-EQC-06, SQ06: đọc lại thu hồi và trạng thái kỹ thuật tại thời điểm bắt đầu.
        var useFrom = now > booking.StartAt ? now : booking.StartAt;
        var (log, evaluation) = await eligibility.EvaluateAsync(equipment, useFrom, booking.EndAt, booking.Id, cancellationToken);
        if (evaluation.Result == EquipmentEligibilityLogResult.Eligible) booking.Start();
        db.LockForUpdate(equipment); // báo hỏng/thu hồi ghi song song trên cùng thiết bị → một bên 412, không bắt đầu dùng thiết bị vừa dừng
        await db.SaveChangesAsync(cancellationToken);

        return new BookingDecisionDto(evaluation.Result == EquipmentEligibilityLogResult.Eligible ? booking.ToDto() : null,
            EligibilityService.ToDto(log, evaluation));
    }

    public async Task<Result<EquipmentBookingDto>> Handle(CompleteEquipmentBookingCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.BookingId, command.RowVersion, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        loaded.Value.Booking.Complete();
        await db.SaveChangesAsync(cancellationToken);
        return loaded.Value.Booking.ToDto();
    }

    public async Task<Result<EquipmentBookingDto>> Handle(CancelEquipmentBookingCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.BookingId, command.RowVersion, cancellationToken);
        if (loaded.IsFailure) return loaded.Error;
        loaded.Value.Booking.Cancel();
        await db.SaveChangesAsync(cancellationToken);
        return loaded.Value.Booking.ToDto();
    }

    public async Task<Result<IReadOnlyList<EquipmentBookingDto>>> Handle(ListEquipmentBookingsQuery query, CancellationToken cancellationToken)
    {
        if (!await access.CanSeeAsync(AssetPermissions.Equipment.Read, query.EquipmentId, cancellationToken)) return CommonErrors.NotFound(nameof(Equipment));
        var items = await db.EquipmentBookings.AsNoTracking().Where(b => b.EquipmentId == query.EquipmentId)
            .WhereIf(query.From.HasValue, b => b.EndAt > query.From)
            .WhereIf(query.To.HasValue, b => b.StartAt < query.To)
            .OrderBy(b => b.StartAt).Select(EquipmentBookingMappings.Projection).ToListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<EquipmentBookingDto>>(items);
    }

    /// <summary>Lịch của chính mình, hoặc của người khác khi có AST.EquipmentBooking.Manage trên thiết bị.</summary>
    private async Task<Result<(EquipmentBooking Booking, Equipment Equipment)>> LoadAsync(Guid id, byte[] rowVersion, CancellationToken cancellationToken)
    {
        var booking = await db.EquipmentBookings.FirstOrDefaultAsync(b => b.Id == id, cancellationToken);
        if (booking is null) return CommonErrors.NotFound(nameof(EquipmentBooking));

        var own = booking.RequestedByUserId == currentUser.UserId;
        var permission = own ? AssetPermissions.EquipmentBooking.Create : AssetPermissions.EquipmentBooking.Manage;
        if (!own && !await permissions.HasPermissionAsync(permission, cancellationToken)) return AssetErrors.BookingNotOwner;
        var equipment = await access.FindAsync(permission, booking.EquipmentId, cancellationToken);
        if (equipment is null) return CommonErrors.NotFound(nameof(EquipmentBooking));

        var version = db.CheckAndTrackVersion(booking, rowVersion);
        if (version.IsFailure) return version.Error;
        return (booking, equipment);
    }
}
