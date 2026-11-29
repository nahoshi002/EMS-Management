using System.Globalization;
using Ems.BuildingBlocks.Application.Imports;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Asset.Contracts;
using Ems.Modules.Asset.Domain;
using Ems.Modules.Organization.Contracts;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Asset.Application.Reports;

// API-AST-06 · thiết kế NAH M05 "Báo cáo: thiết bị theo phòng ban và trạng thái; sắp đến hạn; chi phí sửa chữa; thiếu khi kiểm kê;
// lịch sử người giữ". Có dữ liệu GĐ 2: ba phần đầu (lịch sử người giữ qua GET /Equipment/{id}/Assignments). Kiểm kê chưa có bảng.
// API-EQC-06 · FR-EQC-011 (phần lập kế hoạch: giấy sắp hết hạn, đã có kỳ sau chưa), FR-EQC-001 (thiết bị chưa cấu hình yêu cầu).
// FR-SYS-008: mọi số liệu theo phạm vi quyền đọc của người xem. Đồng bộ 200 JSON/CSV (sổ 06 chưa có bảng công việc nền cho 202).

/// <summary>
/// Kỳ [From, To) (mặc định tháng hiện tại) cho chi phí bảo trì/sửa chữa đã hoàn thành; <paramref name="DueBefore"/> (mặc định hôm nay + 30 ngày)
/// cho bảo trì phòng ngừa sắp/đã quá hạn; <paramref name="DepartmentId"/> = chỉ thiết bị đơn vị đang giữ.
/// </summary>
[RequirePermission(AssetPermissions.Equipment.Report)]
public sealed record GetEquipmentReportQuery(DateOnly? From, DateOnly? To, DateOnly? DueBefore, Guid? DepartmentId, bool Export)
    : IQuery<EquipmentReportDto>;

/// <summary>Giấy hết hạn trong kỳ [From, To) (mặc định 30 ngày từ hôm nay), đếm theo trạng thái, thiết bị chưa cấu hình yêu cầu.</summary>
[RequirePermission(CertificatePermissions.Report)]
public sealed record GetCertificateReportQuery(DateOnly? From, DateOnly? To, EquipmentCertificateKind? Kind, bool Export) : IQuery<CertificateReportDto>;

internal sealed class GetEquipmentReportValidator : AbstractValidator<GetEquipmentReportQuery>
{
    public GetEquipmentReportValidator()
    {
        RuleFor(x => x.To).GreaterThan(x => x.From).When(x => x.From.HasValue && x.To.HasValue).WithMessage(_ => Texts.T("Đến ngày phải sau từ ngày."));
        RuleFor(x => x).Must(x => x.From.HasValue == x.To.HasValue).WithName("From").WithMessage(_ => Texts.T("Nhập đủ cả từ ngày và đến ngày."));
    }
}

internal sealed class GetCertificateReportValidator : AbstractValidator<GetCertificateReportQuery>
{
    public GetCertificateReportValidator()
    {
        RuleFor(x => x.To).GreaterThan(x => x.From).When(x => x.From.HasValue && x.To.HasValue).WithMessage(_ => Texts.T("Đến ngày phải sau từ ngày."));
        RuleFor(x => x).Must(x => x.From.HasValue == x.To.HasValue).WithName("From").WithMessage(_ => Texts.T("Nhập đủ cả từ ngày và đến ngày."));
    }
}

internal sealed class AssetReportHandlers(IAssetDbContext db, AssetAccess access, IOrganizationModuleApi organization, TimeProvider clock) :
    IQueryHandler<GetEquipmentReportQuery, EquipmentReportDto>,
    IQueryHandler<GetCertificateReportQuery, CertificateReportDto>
{
    public async Task<Result<EquipmentReportDto>> Handle(GetEquipmentReportQuery query, CancellationToken cancellationToken)
    {
        var today = clock.GetLocalToday();
        var now = clock.GetUtcNow();
        var from = query.From ?? new DateOnly(today.Year, today.Month, 1);
        var to = query.To ?? from.AddMonths(1);
        var dueBefore = query.DueBefore ?? today.AddDays(30);

        var visible = await access.VisibleAsync(AssetPermissions.Equipment.Read, cancellationToken);
        var holders = await db.EquipmentAssignments.AsNoTracking()
            .Where(a => a.Status == EquipmentAssignmentStatus.Active && a.StartAt <= now && (a.EndAt == null || a.EndAt > now))
            .Select(a => new { a.EquipmentId, a.DepartmentId }).ToListAsync(cancellationToken);
        var holderOf = holders.GroupBy(h => h.EquipmentId).ToDictionary(g => g.Key, g => (Guid?)g.First().DepartmentId);

        var equipment = (await visible.AsNoTracking().Select(e => new { e.Id, e.Code, e.Name, e.LifecycleStatus, e.TechnicalStatus })
                .ToListAsync(cancellationToken))
            .Select(e => new { e.Id, e.Code, e.Name, e.LifecycleStatus, e.TechnicalStatus, Department = holderOf.GetValueOrDefault(e.Id) })
            .Where(e => query.DepartmentId is null || e.Department == query.DepartmentId)
            .ToList();
        var ids = equipment.Select(e => e.Id).ToHashSet();
        var byId = equipment.ToDictionary(e => e.Id);

        var names = await organization.GetDepartmentsAsync(equipment.Where(e => e.Department != null).Select(e => e.Department!.Value).Distinct().ToList(),
            cancellationToken);
        var statuses = equipment.GroupBy(e => (e.Department, e.LifecycleStatus, e.TechnicalStatus))
            .Select(g =>
            {
                var info = g.Key.Department is { } d ? names.GetValueOrDefault(d) : null;
                return new EquipmentStatusRowDto(g.Key.Department, info?.Code, info?.Name, g.Key.LifecycleStatus.ToString(),
                    g.Key.TechnicalStatus.ToString(), g.Count());
            })
            .OrderBy(r => r.DepartmentCode).ThenBy(r => r.LifecycleStatus).ThenBy(r => r.TechnicalStatus).ToList();

        var due = (await db.MaintenanceRequests.AsNoTracking()
                .Where(r => r.Type == MaintenanceRequestType.Preventive && r.DueDate != null && r.DueDate < dueBefore
                            && (r.Status == MaintenanceRequestStatus.Open || r.Status == MaintenanceRequestStatus.In_Progress))
                .Select(r => new { r.Id, r.EquipmentId, DueDate = r.DueDate!.Value, r.Status }).ToListAsync(cancellationToken))
            .Where(r => ids.Contains(r.EquipmentId))
            .OrderBy(r => r.DueDate)
            .Select(r => new MaintenanceDueRowDto(r.Id, r.EquipmentId, byId[r.EquipmentId].Code, byId[r.EquipmentId].Name, r.DueDate,
                r.Status.ToString(), r.DueDate < today))
            .ToList();

        // Hoàn thành là trạng thái cuối: thời điểm sửa cuối = thời điểm hoàn thành.
        var (fromAt, toAt) = (EmsTime.StartOfLocalDayUtc(from), EmsTime.StartOfLocalDayUtc(to));
        var completed = (await db.MaintenanceRequests.AsNoTracking()
                .Where(r => r.Status == MaintenanceRequestStatus.Completed && r.UpdatedAt >= fromAt && r.UpdatedAt < toAt)
                .Select(r => new { r.EquipmentId, r.Type, r.Cost }).ToListAsync(cancellationToken))
            .Where(r => ids.Contains(r.EquipmentId)).ToList();
        var costs = completed.GroupBy(r => r.EquipmentId)
            .Select(g =>
            {
                var preventive = g.Where(r => r.Type == MaintenanceRequestType.Preventive).Sum(r => r.Cost ?? 0);
                var breakdown = g.Where(r => r.Type == MaintenanceRequestType.Breakdown).Sum(r => r.Cost ?? 0);
                return new MaintenanceCostRowDto(g.Key, byId[g.Key].Code, byId[g.Key].Name, g.Count(), preventive, breakdown, preventive + breakdown);
            })
            .OrderByDescending(r => r.TotalCost).ThenBy(r => r.EquipmentCode).ToList();

        if (query.Export)
        {
            db.RecordAccess("Equipment_Report", query.DepartmentId, "Export", new { from, to, dueBefore, departmentId = query.DepartmentId });
            await db.SaveChangesAsync(cancellationToken);
        }

        return new EquipmentReportDto(from, to, dueBefore, equipment.Count, statuses, due, costs);
    }

    public async Task<Result<CertificateReportDto>> Handle(GetCertificateReportQuery query, CancellationToken cancellationToken)
    {
        var today = clock.GetLocalToday();
        var from = query.From ?? today;
        var to = query.To ?? from.AddDays(30);
        var (fromAt, toAt) = (EmsTime.StartOfLocalDayUtc(from), EmsTime.StartOfLocalDayUtc(to));

        var certificates = await (await access.VisibleCertificatesAsync(CertificatePermissions.Read, cancellationToken)).AsNoTracking()
            .WhereIf(query.Kind.HasValue, c => c.Kind == query.Kind)
            .ToListAsync(cancellationToken);

        var statuses = certificates.GroupBy(c => (c.Kind, c.LifecycleStatus, c.VerificationStatus, c.AcceptanceResult))
            .Select(g => new CertificateStatusRowDto(g.Key.Kind.ToString(), g.Key.LifecycleStatus.ToString(), g.Key.VerificationStatus.ToString(),
                g.Key.AcceptanceResult.ToString(), g.Count()))
            .OrderBy(r => r.Kind).ThenBy(r => r.LifecycleStatus).ThenBy(r => r.VerificationStatus).ToList();

        var equipmentIds = certificates.Select(c => c.EquipmentId).Distinct().ToList();
        var codes = await db.Equipment.AsNoTracking().Where(e => equipmentIds.Contains(e.Id)).ToDictionaryAsync(e => e.Id, e => e.Code, cancellationToken);
        var usable = certificates.Where(c => c.LifecycleStatus == EquipmentCertificateLifecycleStatus.Active && c.IsVerifiedAndAccepted).ToList();

        var expiring = usable.Where(c => c.ValidUntilAt is { } until && until >= fromAt && until < toAt)
            .Select(c =>
            {
                var successor = certificates.Where(n => n.PreviousCertificateId == c.Id).MaxBy(n => n.CreatedAt);
                // BR-EQC-05: có giấy hợp lệ khác cùng loại bắt đầu không muộn hơn lúc hết hạn và còn hiệu lực sau đó thì không có khoảng trống.
                var covered = usable.Any(n => n.Id != c.Id && n.EquipmentId == c.EquipmentId && n.Kind == c.Kind
                                              && n.ValidFromAt <= c.ValidUntilAt && (n.ValidUntilAt is null ? n.NoExpiry : n.ValidUntilAt > c.ValidUntilAt));
                return new ExpiringCertificateRowDto(c.Id, c.EquipmentId, codes.GetValueOrDefault(c.EquipmentId) ?? string.Empty, c.Kind.ToString(), c.Number,
                    c.ValidUntilAt!.Value, successor?.Id, successor?.LifecycleStatus.ToString(), !covered);
            })
            .OrderBy(r => r.ValidUntilAt).ThenBy(r => r.EquipmentCode).ToList();

        // FR-EQC-001: thiết bị đang dùng (trong phạm vi) không có yêu cầu nào áp dụng hôm nay → đánh giá sẽ Undetermined.
        var visibleEquipment = await (await access.VisibleAsync(CertificatePermissions.Read, cancellationToken)).AsNoTracking()
            .Where(e => e.LifecycleStatus == EquipmentLifecycleStatus.Active)
            .Select(e => new { e.Id, e.Code, e.Name, e.TypeId }).ToListAsync(cancellationToken);
        var requirements = await db.EquipmentRequirements.AsNoTracking()
            .Where(r => r.EffectiveFrom <= today && (r.EffectiveTo == null || r.EffectiveTo > today))
            .Select(r => new { r.EquipmentId, r.EquipmentTypeId }).ToListAsync(cancellationToken);
        var configuredEquipment = requirements.Where(r => r.EquipmentId != null).Select(r => r.EquipmentId!.Value).ToHashSet();
        var configuredTypes = requirements.Where(r => r.EquipmentTypeId != null).Select(r => r.EquipmentTypeId!.Value).ToHashSet();
        var unconfigured = visibleEquipment.Where(e => !configuredEquipment.Contains(e.Id) && !configuredTypes.Contains(e.TypeId))
            .OrderBy(e => e.Code).Select(e => new UnconfiguredEquipmentRowDto(e.Id, e.Code, e.Name, e.TypeId)).ToList();

        if (query.Export)
        {
            db.RecordAccess("Equipment_Certificate_Report", null, "Export", new { from, to, kind = query.Kind });
            await db.SaveChangesAsync(cancellationToken);
        }

        return new CertificateReportDto(from, to, statuses, expiring, unconfigured);
    }
}

/// <summary>Xuất CSV (UTF-8 có BOM) từng phần báo cáo.</summary>
public static class AssetReportCsv
{
    private static string D(decimal value) => value.ToString("0.####", CultureInfo.InvariantCulture);

    private static string T(DateTimeOffset value) => value.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture);

    /// <summary><paramref name="section"/>: Statuses (mặc định), Due, Costs.</summary>
    public static byte[] Write(EquipmentReportDto report, string? section) => section?.ToLowerInvariant() switch
    {
        "due" => Csv.Write(new[] { new[] { "Equipment_Code", "Equipment_Name", "Maintenance_Request_Due_Date", "Maintenance_Request_Status", "Qua_Han" } }
            .Concat(report.MaintenanceDue.Select(r => new[]
                { r.EquipmentCode, r.EquipmentName, r.DueDate.ToString("yyyy-MM-dd"), r.Status, r.Overdue ? "Co" : "Khong" }))),
        "costs" => Csv.Write(new[] { new[] { "Ky", "Equipment_Code", "Equipment_Name", "So_Yeu_Cau", "Chi_Phi_Bao_Tri", "Chi_Phi_Sua_Chua", "Tong_Chi_Phi" } }
            .Concat(report.Costs.Select(r => new[]
            {
                $"{report.From:yyyy-MM-dd}..{report.To:yyyy-MM-dd}", r.EquipmentCode, r.EquipmentName, r.Requests.ToString(CultureInfo.InvariantCulture),
                D(r.PreventiveCost), D(r.BreakdownCost), D(r.TotalCost),
            }))),
        _ => Csv.Write(new[] { new[] { "Department_Code", "Department_Name", "Equipment_Lifecycle_Status", "Equipment_Technical_Status", "So_Thiet_Bi" } }
            .Concat(report.Statuses.Select(r => new[]
                { r.DepartmentCode ?? "(chưa bàn giao)", r.DepartmentName, r.LifecycleStatus, r.TechnicalStatus, r.Count.ToString(CultureInfo.InvariantCulture) }))),
    };

    /// <summary><paramref name="section"/>: Expiring (mặc định), Statuses, Unconfigured.</summary>
    public static byte[] Write(CertificateReportDto report, string? section) => section?.ToLowerInvariant() switch
    {
        "statuses" => Csv.Write(new[] { new[] { "Equipment_Certificate_Kind", "Equipment_Certificate_Lifecycle_Status",
                "Equipment_Certificate_Verification_Status", "Equipment_Certificate_Acceptance_Result", "So_Giay" } }
            .Concat(report.Statuses.Select(r => new[]
                { r.Kind, r.LifecycleStatus, r.VerificationStatus, r.AcceptanceResult, r.Count.ToString(CultureInfo.InvariantCulture) }))),
        "unconfigured" => Csv.Write(new[] { new[] { "Equipment_Code", "Equipment_Name", "Ly_Do" } }
            .Concat(report.Unconfigured.Select(r => new[] { r.EquipmentCode, r.EquipmentName, "Chưa cấu hình yêu cầu giấy (FR-EQC-001)" }))),
        _ => Csv.Write(new[] { new[] { "Equipment_Code", "Equipment_Certificate_Kind", "Equipment_Certificate_Number",
                "Equipment_Certificate_Valid_Until_At", "Ky_Sau", "Trang_Thai_Ky_Sau", "Khoang_Trong_Sau_Het_Han" } }
            .Concat(report.Expiring.Select(r => new[]
            {
                r.EquipmentCode, r.Kind, r.Number, T(r.ValidUntilAt), r.SuccessorId?.ToString(), r.SuccessorStatus, r.GapAfterExpiry ? "Co" : "Khong",
            }))),
    };
}
