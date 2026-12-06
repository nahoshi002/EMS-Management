namespace Ems.BuildingBlocks.Application.Localization;

/// <summary>
/// Bản dịch gốc của máy chủ và nạp lại bản sửa (ADR-0013) – màn Thư viện ngôn ngữ dùng (2026-12-06). Hạ tầng cài đặt bằng EmsTextProvider.
/// </summary>
public interface ITranslationCatalog
{
    /// <summary>Mọi câu gốc tiếng Việt của máy chủ (msgid) → bản dịch gốc trong <paramref name="language"/> (tiếng Việt: chính câu đó).</summary>
    IReadOnlyDictionary<string, string> Server(string language);

    /// <summary>Nạp lại bản sửa ngay sau khi lưu (mọi tiến trình khác tự nạp sau ≤ 30 giây).</summary>
    void Reload();
}
