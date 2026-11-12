namespace Ems.Modules.Documents.Application;

/// <summary>
/// Xác thực loại nội dung tệp (Document_Version_Mime_Type "Loại nội dung tệp đã xác thực"): phần mở rộng phải được phép
/// và chữ ký đầu tệp phải khớp loại đó. Không tin Content-Type do trình duyệt gửi.
/// </summary>
internal static class FileTypeInspector
{
    private static readonly byte[] Pdf = "%PDF-"u8.ToArray();
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF];
    private static readonly byte[] Zip = [0x50, 0x4B, 0x03, 0x04]; // docx/xlsx là gói OOXML (zip)

    private static readonly Dictionary<string, (string Mime, byte[] Signature)> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        [".pdf"] = ("application/pdf", Pdf),
        [".png"] = ("image/png", Png),
        [".jpg"] = ("image/jpeg", Jpeg),
        [".jpeg"] = ("image/jpeg", Jpeg),
        [".docx"] = ("application/vnd.openxmlformats-officedocument.wordprocessingml.document", Zip),
        [".xlsx"] = ("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", Zip),
    };

    /// <summary>Trả MIME đã xác thực, hoặc null nếu không được phép/không khớp. Đưa luồng về vị trí 0.</summary>
    public static async Task<string?> DetectAsync(string fileName, Stream content, IEnumerable<string> allowedExtensions,
        CancellationToken cancellationToken)
    {
        var extension = Path.GetExtension(fileName);
        if (!allowedExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase) || !Known.TryGetValue(extension, out var known))
            return null;

        var header = new byte[known.Signature.Length];
        content.Position = 0;
        var read = await content.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken);
        content.Position = 0;
        return read == header.Length && header.AsSpan().SequenceEqual(known.Signature) ? known.Mime : null;
    }
}
