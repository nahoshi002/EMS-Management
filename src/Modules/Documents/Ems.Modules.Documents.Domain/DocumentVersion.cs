using Ems.SharedKernel.Domain;

namespace Ems.Modules.Documents.Domain;

/// <summary>
/// Phiên bản bất biến của tệp (bảng chỉ thêm, CL09 <c>Document_Version_Freeze()</c>, FR-DOC-004, FR-DOC-005).
/// Thay tệp = tạo phiên bản mới; ngày hiệu lực nhập cùng tệp và không đổi về sau – muốn đổi thì tạo phiên bản mới.
/// </summary>
public sealed partial class DocumentVersion
{
    public static DocumentVersion Create(Guid companyId, Guid documentId, int versionNumber, string storageKey, string fileName,
        string mimeType, long sizeBytes, string checksum, DateOnly? effectiveFrom, DateOnly? effectiveTo)
    {
        Guard.Against(versionNumber < 1, DocumentErrors.InvalidVersionNumber);
        Guard.Against(sizeBytes <= 0, DocumentErrors.EmptyFile);
        Guard.Against(checksum.Length != 64, DocumentErrors.InvalidChecksum);
        Guard.Against(effectiveFrom.HasValue && effectiveTo.HasValue && effectiveTo <= effectiveFrom, DocumentErrors.EffectiveRangeInvalid);

        return new DocumentVersion
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            DocumentId = Guard.Required(documentId, "documentId"),
            VersionNumber = versionNumber,
            StorageKey = Guard.Required(storageKey, "storageKey", 500),
            FileName = Guard.Required(Path.GetFileName(fileName), "fileName", 300),
            MimeType = Guard.Required(mimeType, "mimeType", 150),
            SizeBytes = sizeBytes,
            Checksum = checksum.ToLowerInvariant(),
            EffectiveFrom = effectiveFrom,
            EffectiveTo = effectiveTo,
        };
    }

    /// <summary>Khoảng [From, To) – quy ước D16; From trống = từ khi phát hành, To trống = chưa hết hiệu lực.</summary>
    public bool IsEffectiveOn(DateOnly date) =>
        (EffectiveFrom is null || EffectiveFrom <= date) && (EffectiveTo is null || date < EffectiveTo);
}

public static class DocumentVersionRules
{
    /// <summary>
    /// FR-DOC-004: tại một thời điểm chỉ có một bản hiện hành cho cùng mã tài liệu – phiên bản số lớn nhất có khoảng hiệu lực
    /// chứa ngày tra cứu. Chỉ áp dụng cho văn bản đã phát hành (bản nháp chưa có bản hiện hành).
    /// </summary>
    public static DocumentVersion? CurrentOn(IEnumerable<DocumentVersion> versions, DateOnly date) =>
        versions.Where(v => v.IsEffectiveOn(date)).MaxBy(v => v.VersionNumber);
}
