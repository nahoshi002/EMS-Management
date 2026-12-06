using Ems.Modules.TimeAttendance.Application.MobilePunches;
using Ems.Modules.TimeAttendance.Domain;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Ems.Modules.TimeAttendance.Infrastructure.Faces;

/// <summary>
/// /health/ready (ADR-0014): mô hình nhận diện khuôn mặt và thư viện OpenCV gốc nạp được trên máy chủ (Linux trong Docker / Windows).
/// Thiếu → Degraded (API vẫn sẵn sàng; chỉ chấm công khuôn mặt và đăng ký mặt báo lỗi) để quản trị biết cần chạy tools/face-models/download.
/// </summary>
internal sealed class FaceModelsHealthCheck(IFaceAnalyzer analyzer) : IHealthCheck
{
    // Ảnh PNG 1×1 trắng: đi qua giải mã + dò mặt để chắc thư viện gốc chạy được (không có mặt → NoFace là đúng).
    private static readonly byte[] Blank = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGP4//8/AAX+Av4N70a4AAAAAElFTkSuQmCC");

    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        if (!analyzer.Available)
            return Task.FromResult(HealthCheckResult.Degraded("Chưa có mô hình nhận diện khuôn mặt (Face__ModelPath)."));
        try
        {
            var status = analyzer.Analyze(Blank).Status;
            return Task.FromResult(status is FaceImageStatus.NoFace or FaceImageStatus.TooSmall
                ? HealthCheckResult.Healthy()
                : HealthCheckResult.Degraded($"Thử phân tích ảnh trả {status}."));
        }
        catch (Exception ex) when (ex is DllNotFoundException or TypeInitializationException or BadImageFormatException)
        {
            return Task.FromResult(HealthCheckResult.Degraded("Không nạp được thư viện OpenCV gốc.", ex));
        }
    }
}
