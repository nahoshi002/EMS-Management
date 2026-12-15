using System.Runtime.InteropServices;
using Ems.Modules.TimeAttendance.Application.MobilePunches;
using Ems.Modules.TimeAttendance.Domain;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenCvSharp;
using OpenCvSharp.Dnn;

namespace Ems.Modules.TimeAttendance.Infrastructure.Faces;

/// <summary>
/// Mô hình nhận diện khuôn mặt (ADR-0014): thư mục chứa hai tệp ONNX của OpenCV Zoo – YuNet (MIT) dò mặt + 5 điểm mốc, SFace (Apache-2.0) trích đặc trưng.
/// Lấy bằng tools/face-models/download.(ps1|sh) (kiểm SHA-256); Docker tải lúc build. Biến môi trường Face__ModelPath.
/// </summary>
public sealed class FaceModelOptions
{
    public const string SectionName = "Face";

    /// <summary>Thư mục mô hình; trống = &lt;thư mục chạy&gt;/face-models, rồi tới tools/face-models/models của repo (máy phát triển).</summary>
    public string? ModelPath { get; set; }

    public string DetectorFile { get; set; } = "face_detection_yunet_2023mar.onnx";

    public string RecognizerFile { get; set; } = "face_recognition_sface_2021dec_int8.onnx";
}

/// <summary>
/// Phân tích ảnh khuôn mặt bằng OpenCV, chạy trong tiến trình API (không gửi ảnh ra ngoài – chốt 2026-12-06).
/// Bước giống FaceRecognizerSF của OpenCV (OpenCvSharp chưa bọc lớp này): YuNet → căn 5 điểm mốc về khuôn 112×112 chuẩn của SFace →
/// blobFromImage(swapRB) → vector 128 chiều (chuẩn hóa L2). Ảnh điện thoại có thể lệch hướng (Android/iOS lưu hướng trong EXIF): imdecode đã áp EXIF;
/// không thấy mặt thì thử xoay 90/180/270 độ.
/// </summary>
internal sealed class OpenCvFaceAnalyzer(IOptions<FaceModelOptions> options, ILogger<OpenCvFaceAnalyzer> logger) : IFaceAnalyzer, IDisposable
{
    private const int MaxSide = 960;
    private const int MinFaceWidth = 60;
    private const float ScoreThreshold = 0.8f;

    /// <summary>Khuôn 5 điểm (mắt phải, mắt trái, mũi, khóe miệng phải, khóe miệng trái) của ảnh 112×112 – giống OpenCV face_recognize.cpp.</summary>
    private static readonly Point2f[] Template =
    [
        new(38.2946f, 51.6963f), new(73.5318f, 51.5014f), new(56.0252f, 71.7366f), new(41.5493f, 92.3655f), new(70.7299f, 92.2041f),
    ];

    private readonly object _gate = new();
    private readonly Lazy<Models?> _models = new(() => Load(options.Value, logger));

    public bool Available => _models.Value is not null;

    public FaceImageResult Analyze(byte[] image)
    {
        var models = _models.Value;
        if (models is null || image.Length == 0) return FaceImageResult.Fail(FaceImageStatus.Unreadable);
        lock (_gate)
        {
            try
            {
                using var decoded = Cv2.ImDecode(image, ImreadModes.Color);
                if (decoded.Empty()) return FaceImageResult.Fail(FaceImageStatus.Unreadable);
                // Ảnh nhỏ hơn bề rộng mặt tối thiểu không thể chứa mặt hợp lệ; YuNet trên ảnh vài điểm ảnh có thể trả khung rác (thấy trên Linux).
                if (Math.Min(decoded.Width, decoded.Height) < MinFaceWidth) return FaceImageResult.Fail(FaceImageStatus.TooSmall);
                using var scaled = Downscale(decoded);
                FaceImageResult? best = null;
                foreach (var rotation in new RotateFlags?[] { null, RotateFlags.Rotate90Clockwise, RotateFlags.Rotate180, RotateFlags.Rotate90Counterclockwise })
                {
                    using var view = new Mat();
                    if (rotation is { } r) Cv2.Rotate(scaled, view, r);
                    else scaled.CopyTo(view);
                    var result = AnalyzeOriented(models, view);
                    if (result.Status != FaceImageStatus.NoFace) return result;
                    best ??= result;
                }
                return best ?? FaceImageResult.Fail(FaceImageStatus.NoFace);
            }
            catch (OpenCVException ex)
            {
                logger.LogWarning(ex, "Không phân tích được ảnh khuôn mặt.");
                return FaceImageResult.Fail(FaceImageStatus.Unreadable);
            }
        }
    }

    private static FaceImageResult AnalyzeOriented(Models models, Mat image)
    {
        using var detector = FaceDetectorYN.Create(models.DetectorPath, "", new Size(image.Width, image.Height), ScoreThreshold, 0.3f, 20,
            Backend.OPENCV, Target.CPU);
        using var faces = new Mat();
        detector.Detect(image, faces);
        if (faces.Empty() || faces.Rows == 0) return FaceImageResult.Fail(FaceImageStatus.NoFace);

        var rows = Enumerable.Range(0, faces.Rows).Select(i => Row(faces, i)).OrderByDescending(r => r[2] * r[3]).ToList();
        var main = rows[0];
        // Có khuôn mặt thứ hai đáng kể (≥ một nửa diện tích) → không rõ ai đang chấm.
        if (rows.Count > 1 && rows[1][2] * rows[1][3] >= 0.5f * main[2] * main[3]) return FaceImageResult.Fail(FaceImageStatus.MultipleFaces);
        if (main[2] < MinFaceWidth) return FaceImageResult.Fail(FaceImageStatus.TooSmall);

        var landmarks = Enumerable.Range(0, 5).Select(k => new Point2f(main[4 + 2 * k], main[5 + 2 * k])).ToArray();
        var embedding = Embed(models, image, landmarks);
        var (rightEye, leftEye, nose) = (landmarks[0], landmarks[1], landmarks[2]);
        var eyeDistance = Math.Max(1.0, Math.Sqrt(Math.Pow(leftEye.X - rightEye.X, 2) + Math.Pow(leftEye.Y - rightEye.Y, 2)));
        var yaw = (nose.X - (rightEye.X + leftEye.X) / 2.0) / eyeDistance;
        return new FaceImageResult(FaceImageStatus.Ok, new AnalyzedFace(embedding, yaw, (int)main[2]));
    }

    private static float[] Embed(Models models, Mat image, Point2f[] landmarks)
    {
        using var from = Mat.FromArray(landmarks);
        using var to = Mat.FromArray(Template);
        using var transform = Cv2.EstimateAffinePartial2D(from, to, null, RobustEstimationAlgorithms.LMEDS);
        using var aligned = new Mat();
        Cv2.WarpAffine(image, aligned, transform, new Size(112, 112));
        using var blob = CvDnn.BlobFromImage(aligned, 1.0, new Size(112, 112), new Scalar(0, 0, 0), swapRB: true, crop: false);
        models.Recognizer.SetInput(blob);
        using var output = models.Recognizer.Forward();
        using var flat = output.Reshape(1, 1);
        var length = (int)flat.Total();
        var vector = new float[length];
        Marshal.Copy(flat.Data, vector, 0, length);
        var norm = Math.Sqrt(vector.Sum(v => (double)v * v));
        if (norm > 0) for (var i = 0; i < length; i++) vector[i] = (float)(vector[i] / norm);
        return vector;
    }

    private static float[] Row(Mat faces, int i) => Enumerable.Range(0, 15).Select(j => faces.At<float>(i, j)).ToArray();

    private static Mat Downscale(Mat image)
    {
        var side = Math.Max(image.Width, image.Height);
        if (side <= MaxSide) return image.Clone();
        var scale = (double)MaxSide / side;
        var resized = new Mat();
        Cv2.Resize(image, resized, new Size((int)(image.Width * scale), (int)(image.Height * scale)), 0, 0, InterpolationFlags.Area);
        return resized;
    }

    private static Models? Load(FaceModelOptions options, ILogger logger)
    {
        foreach (var dir in Candidates(options))
        {
            var detector = Path.Combine(dir, options.DetectorFile);
            var recognizer = Path.Combine(dir, options.RecognizerFile);
            if (!File.Exists(detector) || !File.Exists(recognizer)) continue;
            try
            {
                var net = CvDnn.ReadNetFromOnnx(recognizer) ?? throw new InvalidOperationException("ReadNetFromOnnx trả null.");
                logger.LogInformation("Đã nạp mô hình nhận diện khuôn mặt từ {Path}.", dir);
                return new Models(detector, net);
            }
            catch (Exception ex) when (ex is OpenCVException or InvalidOperationException or DllNotFoundException or TypeInitializationException)
            {
                logger.LogError(ex, "Không nạp được mô hình nhận diện khuôn mặt ở {Path}.", dir);
                return null;
            }
        }
        logger.LogWarning("Chưa có mô hình nhận diện khuôn mặt (Face__ModelPath) – chấm công khuôn mặt và đăng ký mặt sẽ báo lỗi.");
        return null;
    }

    private static IEnumerable<string> Candidates(FaceModelOptions options)
    {
        if (!string.IsNullOrWhiteSpace(options.ModelPath)) yield return options.ModelPath;
        yield return Path.Combine(AppContext.BaseDirectory, "face-models");
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            yield return Path.Combine(dir.FullName, "tools", "face-models", "models");
    }

    public void Dispose()
    {
        if (_models.IsValueCreated) _models.Value?.Recognizer.Dispose();
    }

    private sealed record Models(string DetectorPath, Net Recognizer);
}
