namespace Ems.BuildingBlocks.Application.DataCorrection;

/// <summary>Một bảng trong danh mục sinh từ sổ 06 (công cụ quản trị dữ liệu, chốt 2026-11-28).</summary>
/// <param name="Module">Mã phân hệ (HR, PAY…).</param>
/// <param name="Extension">Bảng mở rộng ngoài sổ 06.</param>
public sealed record CatalogTable(string Module, string Purpose, bool Extension, IReadOnlyDictionary<string, CatalogField> Fields);

/// <param name="Reference">Bảng được tham chiếu (khóa ngoại), null nếu không phải khóa ngoại.</param>
/// <param name="SensitivePermission">Quyền cần có để xem giá trị (vd số định danh).</param>
/// <param name="Internal">Trường nội bộ (khóa kho tệp, mã băm…) – không bao giờ hiện hay sửa.</param>
public sealed record CatalogField(string Meaning, string? Reference, string? SensitivePermission, bool Internal);

public static partial class ModelCatalog
{
    public static CatalogTable? Find(string schema, string table) => Tables.GetValueOrDefault($"{schema}.{table}");
}
