using System.Globalization;
using System.Text;
using Ems.Modules.TimeAttendance.Application.MobilePunches;
using Ems.Modules.TimeAttendance.Domain;

namespace Ems.IntegrationTests;

/// <summary>
/// Bộ phân tích khuôn mặt giả cho kiểm thử tích hợp (chấm công khuôn mặt, 2026-12-06): ảnh người thật không đưa vào repo, nên "ảnh" là chuỗi
/// "FACE|&lt;số người&gt;|&lt;góc quay&gt;" → vector một-nóng theo số người (cùng người cosine = 1, khác người = 0) và góc quay cho thử thách;
/// "NOFACE" → không thấy mặt. Bộ phân tích OpenCV thật được kiểm ở Ems.UnitTests (OpenCvFaceAnalyzerTests).
/// </summary>
public sealed class FakeFaceAnalyzer : IFaceAnalyzer
{
    public bool Available => true;

    public static byte[] Image(int person, double yaw = 0) => Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"FACE|{person}|{yaw}"));

    public static byte[] NoFace => Encoding.UTF8.GetBytes("NOFACE");

    public FaceImageResult Analyze(byte[] image)
    {
        var parts = Encoding.UTF8.GetString(image).Split('|');
        if (parts.Length != 3 || parts[0] != "FACE") return FaceImageResult.Fail(FaceImageStatus.NoFace);
        var vector = new float[128];
        vector[int.Parse(parts[1], CultureInfo.InvariantCulture) % 128] = 1;
        return new FaceImageResult(FaceImageStatus.Ok, new AnalyzedFace(vector, double.Parse(parts[2], CultureInfo.InvariantCulture), 200));
    }
}
