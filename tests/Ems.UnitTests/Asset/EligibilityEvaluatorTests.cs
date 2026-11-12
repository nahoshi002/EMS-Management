using Ems.Modules.Asset.Domain;
using Ems.SharedKernel.Time;

namespace Ems.UnitTests.Asset;

/// <summary>
/// Dịch vụ đánh giá điều kiện sử dụng (CL08, AC13, tài liệu 03 mục 8, BR-EQC-02..05, docs/architecture/equipment-eligibility.md
/// "Ca kiểm thử tối thiểu"). Giờ Việt Nam = UTC+7.
/// </summary>
public sealed class EligibilityEvaluatorTests
{
    private static readonly TimeSpan Vn = TimeSpan.FromHours(7);

    private static DateTimeOffset At(int month, int day, int hour = 0, int minute = 0) => new(2026, month, day, hour, minute, 0, Vn);

    /// <summary>Giấy chỉ ghi ngày (D16): [00:00 from, 00:00 ngày sau to) giờ Việt Nam.</summary>
    private static CertificateFact Paper(DateOnly from, DateOnly? to, EquipmentCertificateKind kind = EquipmentCertificateKind.Calibration,
        EquipmentCertificateLifecycleStatus lifecycle = EquipmentCertificateLifecycleStatus.Active,
        EquipmentCertificateVerificationStatus verification = EquipmentCertificateVerificationStatus.Verified,
        EquipmentCertificateAcceptanceResult acceptance = EquipmentCertificateAcceptanceResult.Accepted,
        bool noExpiry = false, int scopes = 1) =>
        new(Guid.NewGuid(), "G-" + from, kind, lifecycle, verification, acceptance, EmsTime.StartOfLocalDayUtc(from),
            to is { } end ? EmsTime.StartOfLocalDayUtc(end.AddDays(1)) : null, noExpiry, scopes);

    private static RequirementFact Requirement(EquipmentRequirementKind kind = EquipmentRequirementKind.Calibration, bool required = true,
        bool expiryRequired = true, bool equipmentLevel = false, DateOnly? from = null, DateOnly? to = null, int version = 1) =>
        new(Guid.NewGuid(), equipmentLevel, kind, required, expiryRequired, version,
            EmsTime.StartOfLocalDayUtc(from ?? new DateOnly(2020, 1, 1)), to is { } t ? EmsTime.StartOfLocalDayUtc(t) : null);

    private static EligibilityEvaluation Evaluate(DateTimeOffset from, DateTimeOffset to, IReadOnlyCollection<RequirementFact> requirements,
        IReadOnlyCollection<CertificateFact> certificates, EquipmentTechnicalStatus technical = EquipmentTechnicalStatus.Operational,
        EquipmentLifecycleStatus lifecycle = EquipmentLifecycleStatus.Active) =>
        EligibilityEvaluator.Evaluate(lifecycle, technical, from, to, requirements, certificates);

    private static readonly DateOnly Nov1 = new(2026, 11, 1);
    private static readonly DateOnly Nov3 = new(2026, 11, 3);

    [Fact]
    public void Case01_one_valid_certificate_covering_interval_is_eligible()
    {
        var result = Evaluate(At(11, 2, 8), At(11, 2, 17), [Requirement()], [Paper(Nov1, Nov3)]);
        Assert.Equal(EquipmentEligibilityLogResult.Eligible, result.Result);
        Assert.Empty(result.Reasons);
        Assert.Single(result.CertificatesUsed);
    }

    [Fact]
    public void Case02_UAT_X_001_interval_ending_exactly_at_exclusive_end_is_eligible()
    {
        // Giấy ghi hết ngày 03/11: còn hạn đến 23:59:59 ngày 03/11, từ 00:00 ngày 04/11 thì không.
        Assert.Equal(EquipmentEligibilityLogResult.Eligible, Evaluate(At(11, 3, 23), At(11, 4), [Requirement()], [Paper(Nov1, Nov3)]).Result);
        Assert.Equal(EquipmentEligibilityLogResult.Not_Eligible, Evaluate(At(11, 4), At(11, 4, 1), [Requirement()], [Paper(Nov1, Nov3)]).Result);
    }

    [Fact]
    public void Case03_UAT_X_002_interval_past_expiry_is_blocked_with_gap_reason()
    {
        var result = Evaluate(At(11, 3, 23), At(11, 4, 1), [Requirement()], [Paper(Nov1, Nov3)]);

        Assert.Equal(EquipmentEligibilityLogResult.Not_Eligible, result.Result);
        var gap = Assert.Single(result.Reasons);
        Assert.Equal(EligibilityEvaluator.CertificateGap, gap.Code);
        Assert.Equal(At(11, 4), gap.From); // FR-EQC-010: nêu thời điểm không đáp ứng
        Assert.Equal(At(11, 4, 1), gap.To);
    }

    [Fact]
    public void Case04_two_consecutive_certificates_cover_the_interval()
    {
        var result = Evaluate(At(11, 3, 20), At(11, 4, 8), [Requirement()], [Paper(Nov1, Nov3), Paper(new DateOnly(2026, 11, 4), new DateOnly(2026, 12, 31))]);
        Assert.Equal(EquipmentEligibilityLogResult.Eligible, result.Result);
        Assert.Equal(2, result.CertificatesUsed.Count);
    }

    [Fact]
    public void Case05_and_06_UAT_X_003_gap_day_and_future_certificate_do_not_cover()
    {
        // Giấy cũ hết 03/11, giấy mới hiệu lực 05/11: ngày 04/11 trống (BR-EQC-05).
        var certificates = new[] { Paper(Nov1, Nov3), Paper(new DateOnly(2026, 11, 5), new DateOnly(2027, 11, 4)) };
        var result = Evaluate(At(11, 4, 8), At(11, 4, 10), [Requirement()], certificates);
        Assert.Equal(EquipmentEligibilityLogResult.Not_Eligible, result.Result);

        var spanning = Evaluate(At(11, 3, 8), At(11, 5, 8), [Requirement()], certificates);
        var gap = Assert.Single(spanning.Reasons);
        Assert.Equal((At(11, 4), At(11, 5)), (gap.From!.Value, gap.To!.Value));
    }

    [Theory]
    [InlineData(EquipmentCertificateVerificationStatus.Pending, EquipmentCertificateAcceptanceResult.Pending, EligibilityEvaluator.CertificateNotVerified)]
    [InlineData(EquipmentCertificateVerificationStatus.Verified, EquipmentCertificateAcceptanceResult.Not_Accepted, EligibilityEvaluator.CertificateNotAccepted)]
    [InlineData(EquipmentCertificateVerificationStatus.Needs_Info, EquipmentCertificateAcceptanceResult.Pending, EligibilityEvaluator.CertificateNotVerified)]
    public void Case07_UAT_X_005_unverified_or_not_accepted_certificate_does_not_count(
        EquipmentCertificateVerificationStatus verification, EquipmentCertificateAcceptanceResult acceptance, string code)
    {
        var result = Evaluate(At(11, 2, 8), At(11, 2, 9), [Requirement()], [Paper(Nov1, Nov3, verification: verification, acceptance: acceptance)]);
        Assert.Equal(EquipmentEligibilityLogResult.Not_Eligible, result.Result);
        Assert.Contains(result.Reasons, r => r.Code == code); // ghi lý do (UAT-X-005)
    }

    [Fact]
    public void Case08_FR_EQC_008_revoked_certificate_blocks()
    {
        var result = Evaluate(At(11, 2, 8), At(11, 2, 9), [Requirement()], [Paper(Nov1, Nov3, lifecycle: EquipmentCertificateLifecycleStatus.Revoked)]);
        Assert.Equal(EquipmentEligibilityLogResult.Not_Eligible, result.Result);
        Assert.Contains(result.Reasons, r => r.Code == EligibilityEvaluator.CertificateRevoked);
    }

    [Fact]
    public void Case09_FR_EQC_001_no_requirement_configuration_is_undetermined_not_exempt()
    {
        var result = Evaluate(At(11, 2, 8), At(11, 2, 9), [], [Paper(Nov1, Nov3)]);
        Assert.Equal(EquipmentEligibilityLogResult.Undetermined, result.Result);
        Assert.Equal(EligibilityEvaluator.RequirementsNotConfigured, Assert.Single(result.Reasons).Code);
    }

    [Fact]
    public void Case10_explicit_exemption_without_certificates_is_eligible()
    {
        var result = Evaluate(At(11, 2, 8), At(11, 2, 9), [Requirement(required: false)], []);
        Assert.Equal(EquipmentEligibilityLogResult.Eligible, result.Result);
    }

    [Theory]
    [InlineData(EquipmentTechnicalStatus.Faulty)]
    [InlineData(EquipmentTechnicalStatus.Under_Maintenance)]
    public void Case11_UAT_X_008_faulty_equipment_is_blocked_despite_valid_certificate(EquipmentTechnicalStatus technical)
    {
        var result = Evaluate(At(11, 2, 8), At(11, 2, 9), [Requirement()], [Paper(Nov1, Nov3)], technical);
        Assert.Equal(EquipmentEligibilityLogResult.Not_Eligible, result.Result);
        Assert.Equal(EligibilityEvaluator.EquipmentNotOperational, Assert.Single(result.Reasons).Code);
    }

    [Fact]
    public void FR_AST_006_disposed_equipment_is_not_eligible()
    {
        var result = Evaluate(At(11, 2, 8), At(11, 2, 9), [Requirement()], [Paper(Nov1, Nov3)], lifecycle: EquipmentLifecycleStatus.Disposed);
        Assert.Contains(result.Reasons, r => r.Code == EligibilityEvaluator.EquipmentNotActive);
        Assert.Equal(EquipmentEligibilityLogResult.Not_Eligible, result.Result);
    }

    [Fact]
    public void Case12_BR_EQC_04_no_expiry_certificate_not_allowed_when_requirement_needs_expiry()
    {
        var paper = Paper(Nov1, null, noExpiry: true);
        Assert.Equal(EquipmentEligibilityLogResult.Not_Eligible, Evaluate(At(11, 2), At(11, 3), [Requirement(expiryRequired: true)], [paper]).Result);
        Assert.Equal(EquipmentEligibilityLogResult.Eligible, Evaluate(At(11, 2), At(11, 3), [Requirement(expiryRequired: false)], [paper]).Result);
    }

    [Fact]
    public void FR_EQC_005_empty_end_date_without_no_expiry_is_missing_information()
    {
        var result = Evaluate(At(11, 2), At(11, 3), [Requirement(expiryRequired: false)], [Paper(Nov1, null)]);
        Assert.Contains(result.Reasons, r => r.Code == EligibilityEvaluator.CertificateMissingExpiry);
        Assert.Equal(EquipmentEligibilityLogResult.Not_Eligible, result.Result);
    }

    [Fact]
    public void Case13_FR_EQC_012_draft_renewal_does_not_extend_expired_certificate()
    {
        // Kỳ mới đang làm (chưa duyệt) không kéo dài giấy cũ đã hết hạn.
        var renewal = Paper(new DateOnly(2026, 11, 4), new DateOnly(2027, 11, 3), lifecycle: EquipmentCertificateLifecycleStatus.Draft,
            verification: EquipmentCertificateVerificationStatus.Pending, acceptance: EquipmentCertificateAcceptanceResult.Pending);
        var result = Evaluate(At(11, 4, 8), At(11, 4, 9), [Requirement()], [Paper(Nov1, Nov3), renewal]);
        Assert.Equal(EquipmentEligibilityLogResult.Not_Eligible, result.Result);
    }

    [Fact]
    public void Case14_date_only_certificate_valid_until_end_of_local_day()
    {
        var result = Evaluate(At(11, 3, 23, 30), At(11, 3, 23, 59), [Requirement()], [Paper(Nov1, Nov3)]);
        Assert.Equal(EquipmentEligibilityLogResult.Eligible, result.Result);
    }

    [Fact]
    public void FR_EQC_002_UAT_X_004_valid_calibration_does_not_compensate_expired_inspection()
    {
        var requirements = new[] { Requirement(EquipmentRequirementKind.Inspection), Requirement(EquipmentRequirementKind.Calibration) };
        var certificates = new[]
        {
            Paper(new DateOnly(2025, 1, 1), new DateOnly(2026, 10, 31), EquipmentCertificateKind.Inspection),
            Paper(Nov1, new DateOnly(2027, 10, 31), EquipmentCertificateKind.Calibration),
        };

        var result = Evaluate(At(11, 2, 8), At(11, 2, 9), requirements, certificates);

        Assert.Equal(EquipmentEligibilityLogResult.Not_Eligible, result.Result);
        Assert.Equal("Inspection", Assert.Single(result.Reasons).Kind); // nêu rõ kiểm định là yêu cầu chưa đáp ứng
    }

    [Fact]
    public void FR_EQC_003_certificate_without_scope_is_not_used()
    {
        var result = Evaluate(At(11, 2), At(11, 3), [Requirement()], [Paper(Nov1, Nov3, scopes: 0)]);
        Assert.Contains(result.Reasons, r => r.Code == EligibilityEvaluator.CertificateNoScope);
    }

    [Fact]
    public void D07_equipment_level_requirement_overrides_type_level_of_same_kind()
    {
        // Nhóm bắt buộc hiệu chuẩn; riêng thiết bị này được miễn (đã cấu hình) → không cần giấy hiệu chuẩn.
        var result = Evaluate(At(11, 2), At(11, 3),
            [Requirement(required: true), Requirement(required: false, equipmentLevel: true)], []);
        Assert.Equal(EquipmentEligibilityLogResult.Eligible, result.Result);

        // Ngược lại: nhóm miễn nhưng thiết bị bắt buộc.
        var reverse = Evaluate(At(11, 2), At(11, 3), [Requirement(required: false), Requirement(required: true, equipmentLevel: true)], []);
        Assert.Equal(EquipmentEligibilityLogResult.Not_Eligible, reverse.Result);
    }

    [Fact]
    public void Requirement_set_changing_inside_interval_is_evaluated_per_segment()
    {
        // Tài liệu 03 mục 8: chính sách đổi giữa khoảng → đánh giá từng đoạn. Phiên bản 1 miễn đến 05/11, phiên bản 2 bắt buộc từ 05/11.
        var v1 = Requirement(required: false, to: new DateOnly(2026, 11, 5));
        var v2 = Requirement(required: true, from: new DateOnly(2026, 11, 5), version: 2);

        var result = Evaluate(At(11, 4), At(11, 6), [v1, v2], []);

        var gap = Assert.Single(result.Reasons);
        Assert.Equal(At(11, 5), gap.From);
        Assert.Equal(v2.Id, gap.RequirementId);
    }

    [Fact]
    public void Missing_configuration_takes_precedence_but_all_reasons_are_recorded()
    {
        // AC13: không xác định được bộ yêu cầu → Undetermined; lý do kỹ thuật vẫn được ghi (không dừng ở lý do đầu).
        var result = Evaluate(At(11, 2), At(11, 3), [], [], EquipmentTechnicalStatus.Faulty);
        Assert.Equal(EquipmentEligibilityLogResult.Undetermined, result.Result);
        Assert.Equal(2, result.Reasons.Count);
    }

    /// <summary>
    /// Property-based (docs/architecture/equipment-eligibility.md): với tập khoảng ngẫu nhiên, kết luận "phủ trọn" của thuật toán
    /// trùng với kiểm tra từng phút trên khoảng nhỏ.
    /// </summary>
    [Fact]
    public void Coverage_matches_minute_by_minute_check_for_random_certificates()
    {
        var random = new Random(20261111);
        var origin = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero);
        for (var run = 0; run < 400; run++)
        {
            var certificates = Enumerable.Range(0, random.Next(0, 5)).Select(_ =>
            {
                var start = random.Next(0, 300);
                var length = random.Next(1, 120);
                var open = random.Next(0, 10) == 0;
                return new CertificateFact(Guid.NewGuid(), "R", EquipmentCertificateKind.Calibration, EquipmentCertificateLifecycleStatus.Active,
                    EquipmentCertificateVerificationStatus.Verified, EquipmentCertificateAcceptanceResult.Accepted,
                    origin.AddMinutes(start), open ? null : origin.AddMinutes(start + length), NoExpiry: open, ScopeCount: 1);
            }).ToList();
            var useFrom = random.Next(0, 300);
            var useTo = useFrom + random.Next(1, 120);

            var result = Evaluate(origin.AddMinutes(useFrom), origin.AddMinutes(useTo), [Requirement(expiryRequired: false)], certificates);

            var everyMinuteCovered = Enumerable.Range(useFrom, useTo - useFrom).All(m =>
                certificates.Any(c => c.FromAt <= origin.AddMinutes(m) && (c.UntilAt is null || origin.AddMinutes(m) < c.UntilAt)));
            Assert.Equal(everyMinuteCovered, result.Result == EquipmentEligibilityLogResult.Eligible);
        }
    }
}
