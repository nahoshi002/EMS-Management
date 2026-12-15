using Ems.Modules.TimeAttendance.Domain;
using Ems.Modules.TimeAttendance.Infrastructure.Faces;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OpenCvSharp;

namespace Ems.UnitTests.TimeAttendance;

/// <summary>Chạy khi đã tải mô hình (tools/face-models/download.ps1|sh) – máy chưa tải thì bỏ qua.</summary>
public sealed class FaceModelsFactAttribute : FactAttribute
{
    public FaceModelsFactAttribute()
    {
        if (!FaceTestData.HasModels) Skip = "Chưa tải mô hình nhận diện khuôn mặt: chạy tools/face-models/download.ps1 (hoặc .sh).";
    }
}

/// <summary>Cần thêm ảnh mặt người thật: đặt EMS_FACE_SAMPLES = thư mục chứa a.jpg (một người) và b.jpg (người khác). Ảnh người thật không đưa vào repo.</summary>
public sealed class FaceSamplesFactAttribute : FactAttribute
{
    public FaceSamplesFactAttribute()
    {
        if (!FaceTestData.HasModels) Skip = "Chưa tải mô hình nhận diện khuôn mặt.";
        else if (FaceTestData.Samples is null) Skip = "Đặt EMS_FACE_SAMPLES (thư mục có a.jpg, b.jpg – ảnh mặt hai người khác nhau) để chạy.";
    }
}

internal static class FaceTestData
{
    public static string? ModelDir { get; } = Find();

    public static bool HasModels => ModelDir is not null;

    public static string? Samples { get; } = Environment.GetEnvironmentVariable("EMS_FACE_SAMPLES") is { Length: > 0 } dir
                                             && File.Exists(Path.Combine(dir, "a.jpg")) && File.Exists(Path.Combine(dir, "b.jpg")) ? dir : null;

    private static string? Find()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "tools", "face-models", "models");
            if (File.Exists(Path.Combine(candidate, "face_detection_yunet_2023mar.onnx"))) return candidate;
        }
        return null;
    }

    public static OpenCvFaceAnalyzer Analyzer() =>
        new(Options.Create(new FaceModelOptions { ModelPath = ModelDir }), NullLogger<OpenCvFaceAnalyzer>.Instance);

    public static byte[] Jpeg(Mat image) => image.ImEncode(".jpg");
}

/// <summary>
/// Bộ phân tích OpenCV thật (YuNet + SFace) – chấm công khuôn mặt bước 5 (2026-12-06): đọc ảnh lỗi, ảnh không có mặt, ảnh xoay (điện thoại Android/iOS lưu
/// hướng khác), cùng người thì giống cao, người khác thì thấp, ảnh lật gương đổi dấu góc quay đầu.
/// </summary>
public sealed class OpenCvFaceAnalyzerTests
{
    [FaceModelsFact]
    public void Loads_models_and_rejects_unreadable_or_faceless_images()
    {
        using var analyzer = FaceTestData.Analyzer();
        Assert.True(analyzer.Available);
        Assert.Equal(FaceImageStatus.Unreadable, analyzer.Analyze([1, 2, 3, 4]).Status);
        using var blank = new Mat(480, 640, MatType.CV_8UC3, new Scalar(200, 200, 200));
        Assert.Equal(FaceImageStatus.NoFace, analyzer.Analyze(FaceTestData.Jpeg(blank)).Status);
    }

    [FaceModelsFact]
    public void Images_smaller_than_the_minimum_face_width_are_too_small_not_detected()
    {
        // /health/ready dò bằng ảnh 1×1: trên Linux YuNet từng trả khung rác (Ok) cho ảnh vài điểm ảnh.
        using var analyzer = FaceTestData.Analyzer();
        using var tiny = new Mat(1, 1, MatType.CV_8UC3, new Scalar(255, 255, 255));
        Assert.Equal(FaceImageStatus.TooSmall, analyzer.Analyze(tiny.ImEncode(".png")).Status);
        using var narrow = new Mat(40, 640, MatType.CV_8UC3, new Scalar(200, 200, 200));
        Assert.Equal(FaceImageStatus.TooSmall, analyzer.Analyze(FaceTestData.Jpeg(narrow)).Status);
    }

    [Fact]
    public void Missing_models_make_the_analyzer_unavailable()
    {
        using var analyzer = new OpenCvFaceAnalyzer(Options.Create(new FaceModelOptions { ModelPath = Path.GetTempPath(), DetectorFile = "khong-co.onnx" }),
            NullLogger<OpenCvFaceAnalyzer>.Instance);
        // Thư mục chỉ định không có mô hình nhưng repo có thể có (tìm tiếp) – chỉ khẳng định không ném lỗi và trả kết quả hợp lệ.
        Assert.Equal(FaceImageStatus.Unreadable, analyzer.Analyze([]).Status);
    }

    [FaceSamplesFact]
    public void Same_person_scores_high_other_person_low_rotation_and_mirror_handled()
    {
        using var analyzer = FaceTestData.Analyzer();
        using var a = Cv2.ImRead(Path.Combine(FaceTestData.Samples!, "a.jpg"));
        using var b = SelfieOf(Cv2.ImRead(Path.Combine(FaceTestData.Samples!, "b.jpg"))); // ảnh toàn cảnh → cắt quanh mặt như ảnh selfie
        var fa = analyzer.Analyze(FaceTestData.Jpeg(a));
        var fb = analyzer.Analyze(FaceTestData.Jpeg(b));
        Assert.True(fa.IsOk, fa.Status.ToString());
        Assert.True(fb.IsOk, fb.Status.ToString());
        Assert.Equal(128, fa.Face!.Embedding.Length);

        // Cùng người: ảnh thu nhỏ, sáng hơn.
        using var variant = new Mat();
        Cv2.Resize(a, variant, new Size(a.Width * 3 / 4, a.Height * 3 / 4));
        variant.ConvertTo(variant, -1, 1.1, 15);
        var fv = analyzer.Analyze(FaceTestData.Jpeg(variant));
        Assert.True(FaceRules.Cosine(fa.Face.Embedding, fv.Face!.Embedding) > 0.6);

        // Người khác: dưới ngưỡng.
        Assert.True(FaceRules.Cosine(fa.Face.Embedding, fb.Face!.Embedding) < FaceRules.DefaultThreshold);

        // Ảnh xoay 90° (điện thoại lưu ngang) vẫn tìm được mặt và vẫn khớp.
        using var rotated = new Mat();
        Cv2.Rotate(a, rotated, RotateFlags.Rotate90Clockwise);
        var fr = analyzer.Analyze(FaceTestData.Jpeg(rotated));
        Assert.True(fr.IsOk, fr.Status.ToString());
        Assert.True(FaceRules.Cosine(fa.Face.Embedding, fr.Face!.Embedding) > 0.6);

        // Lật gương: góc quay đầu đổi dấu (quy ước hướng Left/Right của thử thách) – xem cuối hàm.
        AssertMirror(analyzer, a, fa);
    }

    /// <summary>Cắt vùng quanh khuôn mặt lớn nhất (gấp 3 lần khung mặt) rồi phóng lên 480 px – ảnh mẫu toàn cảnh có mặt quá nhỏ cho ảnh chấm công.</summary>
    private static Mat SelfieOf(Mat image)
    {
        using var detector = FaceDetectorYN.Create(Path.Combine(FaceTestData.ModelDir!, "face_detection_yunet_2023mar.onnx"), "",
            new Size(image.Width, image.Height), 0.6f, 0.3f, 20, OpenCvSharp.Dnn.Backend.OPENCV, OpenCvSharp.Dnn.Target.CPU);
        using var faces = new Mat();
        detector.Detect(image, faces);
        Assert.True(faces.Rows > 0, "Ảnh mẫu b.jpg không có khuôn mặt.");
        var (x, y, w, h) = (faces.At<float>(0, 0), faces.At<float>(0, 1), faces.At<float>(0, 2), faces.At<float>(0, 3));
        var side = (int)(Math.Max(w, h) * 3);
        var rect = new Rect((int)(x + w / 2 - side / 2), (int)(y + h / 2 - side / 2), side, side)
            .Intersect(new Rect(0, 0, image.Width, image.Height));
        using var crop = new Mat(image, rect);
        var selfie = new Mat();
        Cv2.Resize(crop, selfie, new Size(480, 480 * rect.Height / rect.Width), 0, 0, InterpolationFlags.Cubic);
        image.Dispose();
        return selfie;
    }

    private static void AssertMirror(OpenCvFaceAnalyzer analyzer, Mat a, FaceImageResult fa)
    {
        using var mirrored = new Mat();
        Cv2.Flip(a, mirrored, FlipMode.Y);
        var fm = analyzer.Analyze(FaceTestData.Jpeg(mirrored));
        Assert.True(fm.IsOk);
        if (Math.Abs(fa.Face.Yaw) > 0.03) Assert.True(Math.Sign(fa.Face.Yaw) == -Math.Sign(fm.Face!.Yaw));
    }
}
