using System.Globalization;
using Ems.BuildingBlocks.Application.Exports;
using Ems.BuildingBlocks.Application.Paging;
using Ems.Modules.Asset.Application.Assets;
using Ems.Modules.Asset.Domain;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Asset.Application;

// FR-SYS-006 xuất theo quyền: cùng quyền đọc, phạm vi và bộ lọc với API danh sách (API-AST-01, API-EQC-01). Cột theo sổ 06.

internal sealed class EquipmentExportHandler(IAssetDbContext db, AssetAccess access, TimeProvider clock) : IExportHandler
{
    public string ExportType => nameof(Equipment);

    public string RequiredPermission => AssetPermissions.Equipment.Read;

    public bool SupportsColumnFilters => true;

    public IReadOnlyList<string> Filters { get; } = ["Search", "Type_ID", "Lifecycle_Status", "Technical_Status", "Department_ID", "Not_Operational"];

    public async Task<Result<ExportTable>> ExportAsync(ExportFilters filters, int maxRows, CancellationToken cancellationToken = default)
    {
        var notOperational = string.Equals(filters.Text("Not_Operational"), "true", StringComparison.OrdinalIgnoreCase);
        var type = filters.Guid("Type_ID");
        var lifecycle = filters.Enum<EquipmentLifecycleStatus>("Lifecycle_Status");
        var technical = filters.Enum<EquipmentTechnicalStatus>("Technical_Status");
        var department = filters.Guid("Department_ID");
        if (type.IsFailure) return type.Error;
        if (lifecycle.IsFailure) return lifecycle.Error;
        if (technical.IsFailure) return technical.Error;
        if (department.IsFailure) return department.Error;

        var visible = await access.VisibleAsync(AssetPermissions.Equipment.Read, cancellationToken);
        var columns = visible.AsNoTracking().ApplyFilters(filters.Columns, EquipmentQueryHandlers.Sort);
        if (columns.IsFailure) return columns.Error;
        var rows = await (from e in EquipmentListFilter.Apply(columns.Value, db, clock.GetUtcNow(), filters.Text("Search"), type.Value,
                              lifecycle.Value, technical.Value, department.Value)
                              // Như danh sách (thẻ trang chủ AST.Equipment_Not_Operational).
                              .WhereIf(notOperational, e => e.LifecycleStatus == EquipmentLifecycleStatus.Active
                                                            && e.TechnicalStatus != EquipmentTechnicalStatus.Operational)
                          join t in db.EquipmentTypes.AsNoTracking() on e.TypeId equals t.Id
                          orderby e.Code
                          select new { e.Code, e.Name, TypeCode = t.Code, e.Model, e.SerialNumber, e.TechnicalStatus, e.LifecycleStatus })
            .Take(maxRows + 1).ToListAsync(cancellationToken);

        return new ExportTable(
            ["Equipment_Code", "Equipment_Name", "Equipment_Type_Code", "Equipment_Model", "Equipment_Serial_Number",
                "Equipment_Technical_Status", "Equipment_Lifecycle_Status"],
            rows.Select(r => (IReadOnlyList<string?>)
                [r.Code, r.Name, r.TypeCode, r.Model, r.SerialNumber, r.TechnicalStatus.ToString(), r.LifecycleStatus.ToString()]).ToList());
    }
}

internal sealed class CertificateExportHandler(IAssetDbContext db, AssetAccess access, TimeProvider clock) : IExportHandler
{
    public string ExportType => "Equipment_Certificate";

    public string RequiredPermission => CertificatePermissions.Read;

    public bool SupportsColumnFilters => true;

    public IReadOnlyList<string> Filters { get; } = ["Search", "Equipment_ID", "Kind", "Lifecycle_Status", "Verification_Status", "Expiry"];

    public async Task<Result<ExportTable>> ExportAsync(ExportFilters filters, int maxRows, CancellationToken cancellationToken = default)
    {
        var equipmentId = filters.Guid("Equipment_ID");
        var kind = filters.Enum<EquipmentCertificateKind>("Kind");
        var lifecycle = filters.Enum<EquipmentCertificateLifecycleStatus>("Lifecycle_Status");
        var verification = filters.Enum<EquipmentCertificateVerificationStatus>("Verification_Status");
        if (equipmentId.IsFailure) return equipmentId.Error;
        if (kind.IsFailure) return kind.Error;
        if (lifecycle.IsFailure) return lifecycle.Error;
        if (verification.IsFailure) return verification.Error;
        var search = filters.Text("Search");

        var visible = await access.VisibleCertificatesAsync(CertificatePermissions.Read, cancellationToken);
        // Expiry=Expired|Expiring như màn danh sách (gộp 2026-11-29 – bộ xuất trước đây thiếu bộ lọc này).
        List<Guid>? expiryIds = null;
        if (filters.Text("Expiry") is { } expiry)
        {
            var today = Ems.SharedKernel.Time.EmsTime.GetLocalToday(clock);
            expiryIds = (await Certificates.CertificateExpiry.LatestAsync(visible, db, cancellationToken))
                .Where(x => Certificates.CertificateExpiry.Matches(expiry, x.End, today)).Select(x => x.Id).ToList();
        }
        var columns = visible.AsNoTracking().WhereIf(expiryIds is not null, c => expiryIds!.Contains(c.Id))
            .ApplyFilters(filters.Columns, Certificates.CertificateQueryHandlers.Sort);
        if (columns.IsFailure) return columns.Error;
        var rows = await (from c in columns.Value
                              .WhereIf(search is not null, c => c.Number.Contains(search!) || c.Issuer.Contains(search!))
                              .WhereIf(equipmentId.Value.HasValue, c => c.EquipmentId == equipmentId.Value)
                              .WhereIf(kind.Value.HasValue, c => c.Kind == kind.Value)
                              .WhereIf(lifecycle.Value.HasValue, c => c.LifecycleStatus == lifecycle.Value)
                              .WhereIf(verification.Value.HasValue, c => c.VerificationStatus == verification.Value)
                          join e in db.Equipment.AsNoTracking() on c.EquipmentId equals e.Id
                          orderby e.Code, c.ValidFromAt
                          select new { EquipmentCode = e.Code, c })
            .Take(maxRows + 1).ToListAsync(cancellationToken);

        static string? At(DateTimeOffset? value) => value?.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture);

        return new ExportTable(
            ["Equipment_Code", "Equipment_Certificate_Kind", "Equipment_Certificate_Number", "Equipment_Certificate_Issuer",
                "Equipment_Certificate_Performed_Date", "Equipment_Certificate_Issued_Date", "Equipment_Certificate_Valid_From",
                "Equipment_Certificate_Valid_To", "Equipment_Certificate_Valid_From_At", "Equipment_Certificate_Valid_Until_At",
                "Equipment_Certificate_Time_Basis", "Equipment_Certificate_No_Expiry", "Equipment_Certificate_Verification_Status",
                "Equipment_Certificate_Acceptance_Result", "Equipment_Certificate_Lifecycle_Status"],
            rows.Select(r => (IReadOnlyList<string?>)
            [
                r.EquipmentCode, r.c.Kind.ToString(), r.c.Number, r.c.Issuer, ExportFilters.Format(r.c.PerformedDate), ExportFilters.Format(r.c.IssuedDate),
                ExportFilters.Format(r.c.ValidFrom), ExportFilters.Format(r.c.ValidTo), At(r.c.ValidFromAt), At(r.c.ValidUntilAt),
                r.c.TimeBasis.ToString(), r.c.NoExpiry ? "1" : "0", r.c.VerificationStatus.ToString(), r.c.AcceptanceResult.ToString(),
                r.c.LifecycleStatus.ToString(),
            ]).ToList());
    }
}
