using System.Text;
using Ems.Modules.HumanResource.Application.Personnel;
using Microsoft.Extensions.Logging;
using OpenCvSharp;

namespace Ems.Modules.HumanResource.Infrastructure.Identity;

/// <summary>
/// Xác thực CCCD (bước 6, 2026-12-06): đọc QR trên ảnh thẻ và ghép ảnh hai mặt bằng OpenCV, chạy trên máy chủ EMS (không gửi ảnh ra ngoài).
/// Ảnh điện thoại: imdecode áp hướng EXIF; QR nhỏ trong ảnh lớn → thử ảnh gốc, ảnh xám tăng tương phản, ảnh phóng to, và xoay 90/180/270 độ.
/// Chuỗi QR CCCD là UTF-8 (họ tên, địa chỉ có dấu) – đọc lại byte thô nếu thư viện trả theo bảng mã khác.
/// </summary>
internal sealed class OpenCvIdentityImageTools(ILogger<OpenCvIdentityImageTools> logger) : IIdentityImageTools
{
    private const int MaxSide = 2000;

    public string? DecodeQr(byte[] image)
    {
        if (image.Length == 0) return null;
        try
        {
            using var decoded = Cv2.ImDecode(image, ImreadModes.Color);
            if (decoded.Empty()) return null;
            using var scaled = Resize(decoded, MaxSide);
            using var gray = new Mat();
            Cv2.CvtColor(scaled, gray, ColorConversionCodes.BGR2GRAY);
            using var equalized = new Mat();
            Cv2.EqualizeHist(gray, equalized);
            foreach (var candidate in new[] { scaled, gray, equalized })
                foreach (var rotation in new RotateFlags?[] { null, RotateFlags.Rotate90Clockwise, RotateFlags.Rotate180, RotateFlags.Rotate90Counterclockwise })
                {
                    using var view = new Mat();
                    if (rotation is { } r) Cv2.Rotate(candidate, view, r);
                    else candidate.CopyTo(view);
                    if (Decode(view) is { } text) return text;
                }
            return null;
        }
        catch (OpenCVException ex)
        {
            logger.LogWarning(ex, "Không đọc được QR trên ảnh CCCD.");
            return null;
        }
    }

    public byte[] Combine(byte[] front, byte[] back)
    {
        using var a = Cv2.ImDecode(front, ImreadModes.Color);
        using var b = Cv2.ImDecode(back, ImreadModes.Color);
        if (a.Empty() || b.Empty()) return a.Empty() ? back : front;
        const int width = 1200; // đủ đọc chữ trên thẻ, tệp nhỏ
        using var top = ResizeWidth(a, width);
        using var bottom = ResizeWidth(b, width);
        using var both = new Mat();
        Cv2.VConcat(top, bottom, both);
        Cv2.ImEncode(".jpg", both, out var bytes, new ImageEncodingParam(ImwriteFlags.JpegQuality, 85));
        return bytes;
    }

    private static string? Decode(Mat image)
    {
        using var detector = new QRCodeDetector();
        var text = detector.DetectAndDecode(image, out _);
        if (string.IsNullOrEmpty(text)) return null;
        return Utf8(text);
    }

    /// <summary>Nếu chuỗi trả về là UTF-8 bị đọc theo Latin-1 (ký tự "Ã", "á»"…) thì dựng lại UTF-8.</summary>
    internal static string Utf8(string text)
    {
        if (!text.Any(c => c is >= '\u0080' and <= 'ÿ')) return text;
        try
        {
            var bytes = Encoding.Latin1.GetBytes(text);
            var decoded = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);
            return decoded;
        }
        catch (DecoderFallbackException)
        {
            return text;
        }
    }

    private static Mat Resize(Mat image, int maxSide)
    {
        var side = Math.Max(image.Width, image.Height);
        if (side <= maxSide) return image.Clone();
        var scale = (double)maxSide / side;
        var result = new Mat();
        Cv2.Resize(image, result, new Size((int)(image.Width * scale), (int)(image.Height * scale)), 0, 0, InterpolationFlags.Area);
        return result;
    }

    private static Mat ResizeWidth(Mat image, int width)
    {
        var result = new Mat();
        Cv2.Resize(image, result, new Size(width, Math.Max(1, image.Height * width / image.Width)), 0, 0, InterpolationFlags.Area);
        return result;
    }
}
