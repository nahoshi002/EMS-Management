using System.Text.Json;
using System.Text.Json.Serialization;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Asset.Contracts;
using Ems.Modules.Asset.Domain;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Asset.Application.Eligibility;

/// <summary>
/// Nạp dữ liệu hiện hành (yêu cầu theo nhóm + theo thiết bị, giấy của đúng thiết bị kèm số dòng phạm vi), chạy
/// <see cref="EligibilityEvaluator"/> và thêm một dòng Equipment_Eligibility_Log (CL08 <c>Equipment_Record_Evidence()</c>, BR-EQC-06).
/// Luôn đọc trực tiếp CSDL tại lúc giao dịch, không dựa vào cờ do tác vụ nền cập nhật (BR-EQC-07).
/// Người gọi chịu trách nhiệm SaveChanges (ghi nhật ký cùng giao dịch với lịch nếu có).
/// </summary>
internal sealed class EligibilityService(IAssetDbContext db, ICurrentUser currentUser, TimeProvider clock)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>Đánh giá và thêm nhật ký trong một bước (khi không cần biết kết quả trước để tạo lịch).</summary>
    public async Task<(EquipmentEligibilityLog Log, EligibilityEvaluation Evaluation)> EvaluateAsync(
        Equipment equipment, DateTimeOffset useFrom, DateTimeOffset useTo, Guid? bookingId, CancellationToken cancellationToken)
    {
        var evaluation = await EvaluateOnlyAsync(equipment, useFrom, useTo, cancellationToken);
        return (Record(equipment, useFrom, useTo, bookingId, evaluation), evaluation);
    }

    public async Task<EligibilityEvaluation> EvaluateOnlyAsync(Equipment equipment, DateTimeOffset useFrom, DateTimeOffset useTo,
        CancellationToken cancellationToken)
    {
        var requirements = await db.EquipmentRequirements.AsNoTracking()
            .Where(r => r.EquipmentId == equipment.Id || (r.EquipmentId == null && r.EquipmentTypeId == equipment.TypeId))
            .ToListAsync(cancellationToken);
        var certificates = await db.EquipmentCertificates.AsNoTracking()
            .Where(c => c.EquipmentId == equipment.Id && c.LifecycleStatus != EquipmentCertificateLifecycleStatus.Draft)
            .Select(c => new { Certificate = c, Scopes = db.EquipmentCertificateScopes.Count(s => s.EquipmentCertificateId == c.Id) })
            .ToListAsync(cancellationToken);

        return EligibilityEvaluator.Evaluate(equipment.LifecycleStatus, equipment.TechnicalStatus, useFrom, useTo,
            requirements.Select(RequirementFact.From).ToList(),
            certificates.Select(c => CertificateFact.From(c.Certificate, c.Scopes)).ToList());
    }

    /// <summary>Thêm nhật ký đánh giá (bảng chỉ thêm); <paramref name="bookingId"/> gắn lịch khi đánh giá phục vụ đặt/bắt đầu lịch.</summary>
    public EquipmentEligibilityLog Record(Equipment equipment, DateTimeOffset useFrom, DateTimeOffset useTo, Guid? bookingId,
        EligibilityEvaluation evaluation)
    {
        var evidence = new
        {
            equipment = new { equipment.Id, equipment.Code, equipment.TypeId, lifecycle = equipment.LifecycleStatus, technical = equipment.TechnicalStatus },
            interval = new { useFrom, useTo },
            requirements = evaluation.RequirementsUsed,
            certificates = evaluation.CertificatesUsed,
            result = evaluation.Result,
        };
        var log = EquipmentEligibilityLog.Create(currentUser.CompanyId, equipment.Id, bookingId, clock.GetUtcNow(), useFrom, useTo,
            evaluation.Result, JsonSerializer.Serialize(evaluation.Reasons, Json), JsonSerializer.Serialize(evidence, Json));
        db.EquipmentEligibilityLogs.Add(log);
        return log;
    }

    public static EligibilityResultDto ToDto(EquipmentEligibilityLog log, EligibilityEvaluation evaluation) =>
        new(log.Id, log.EquipmentId, log.EquipmentBookingId, log.EvaluatedAt, log.UseFrom, log.UseTo, log.Result.ToString(),
            evaluation.Reasons.Select(r => new EligibilityReasonDto(r.Code, r.Message, r.Kind, r.RequirementId, r.CertificateId, r.From, r.To)).ToList());

    public static IReadOnlyList<EligibilityReasonDto> ReadReasons(string json) =>
        JsonSerializer.Deserialize<List<EligibilityReasonDto>>(json, Json) ?? [];
}
