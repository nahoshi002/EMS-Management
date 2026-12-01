namespace Ems.Modules.Asset.Domain;

/// <summary>Yêu cầu giấy dùng khi đánh giá – đã chuẩn hóa về thời điểm [FromAt, UntilAt).</summary>
public sealed record RequirementFact(
    Guid Id, bool EquipmentLevel, EquipmentRequirementKind Kind, bool IsRequired, bool ExpiryRequired, int VersionNumber,
    DateTimeOffset FromAt, DateTimeOffset? UntilAt)
{
    public static RequirementFact From(EquipmentRequirement r) =>
        new(r.Id, r.EquipmentId is not null, r.Kind, r.IsRequired, r.ExpiryRequired, r.VersionNumber, r.FromAt, r.UntilAt);
}

/// <summary>Giấy của đúng thiết bị đang đánh giá, đọc trạng thái mới nhất tại thời điểm đánh giá (BR-EQC-06).</summary>
public sealed record CertificateFact(
    Guid Id, string Number, EquipmentCertificateKind Kind, EquipmentCertificateLifecycleStatus Lifecycle,
    EquipmentCertificateVerificationStatus Verification, EquipmentCertificateAcceptanceResult Acceptance,
    DateTimeOffset FromAt, DateTimeOffset? UntilAt, bool NoExpiry, int ScopeCount)
{
    public static CertificateFact From(EquipmentCertificate c, int scopeCount) =>
        new(c.Id, c.Number, c.Kind, c.LifecycleStatus, c.VerificationStatus, c.AcceptanceResult, c.ValidFromAt, c.ValidUntilAt, c.NoExpiry, scopeCount);
}

/// <summary>Một lý do (mã ổn định) – nêu yêu cầu/giấy liên quan và khoảng thời gian không đáp ứng (FR-EQC-010).</summary>
public sealed record EligibilityReason(
    string Code, string Message, string? Kind = null, Guid? RequirementId = null, Guid? CertificateId = null,
    DateTimeOffset? From = null, DateTimeOffset? To = null);

public sealed record EligibilityEvaluation(
    EquipmentEligibilityLogResult Result, IReadOnlyList<EligibilityReason> Reasons,
    IReadOnlyList<RequirementFact> RequirementsUsed, IReadOnlyList<CertificateFact> CertificatesUsed);

/// <summary>
/// Dịch vụ đánh giá điều kiện sử dụng thiết bị (CL08 <c>Equipment_Evaluate_Interval()</c>, AC13, tài liệu 03 mục 8,
/// FR-EQC-009, BR-EQC-02..05). Hàm thuần: không đọc đồng hồ, không đọc CSDL – tầng ứng dụng nạp dữ liệu và ghi nhật ký.
/// <list type="number">
/// <item>Khoảng sử dụng [useFrom, useTo): bao gồm đầu, loại trừ cuối (BR-EQC-03).</item>
/// <item>Bộ yêu cầu xét theo từng đoạn thời gian (chính sách đổi giữa khoảng → đánh giá từng đoạn – tài liệu 03 mục 8).
///   Mỗi loại: yêu cầu theo thiết bị ghi đè yêu cầu theo nhóm (D07). Đoạn không có yêu cầu nào → Undetermined (FR-EQC-001, AC13).</item>
/// <item>Vòng đời Active và kỹ thuật Operational, nếu không → Not_Eligible (BR-EQC-02, UAT-X-008).</item>
/// <item>Mỗi yêu cầu bắt buộc: hợp các khoảng của giấy đúng loại, Active, Verified + Accepted, có phạm vi, thời hạn đủ thông tin
///   phải phủ trọn đoạn; mọi khoảng trống đều là lý do (BR-EQC-05). Kiểm định và hiệu chuẩn độc lập (FR-EQC-002).</item>
/// <item>Kết luận: thiếu cấu hình → Undetermined (AC13 dừng ở bước cấu hình); còn lý do khác → Not_Eligible; không lý do → Eligible.
///   Ghi đủ mọi lý do, không dừng ở lý do đầu tiên.</item>
/// </list>
/// </summary>
public static class EligibilityEvaluator
{
    public const string RequirementsNotConfigured = "REQUIREMENTS_NOT_CONFIGURED";
    public const string EquipmentNotActive = "EQUIPMENT_NOT_ACTIVE";
    public const string EquipmentNotOperational = "EQUIPMENT_NOT_OPERATIONAL";
    public const string CertificateGap = "CERTIFICATE_NOT_COVERING";
    public const string CertificateNotVerified = "CERTIFICATE_NOT_VERIFIED";
    public const string CertificateNotAccepted = "CERTIFICATE_NOT_ACCEPTED";
    public const string CertificateRevoked = "CERTIFICATE_REVOKED";
    public const string CertificateNotApproved = "CERTIFICATE_NOT_APPROVED";
    public const string CertificateNoScope = "CERTIFICATE_NO_SCOPE";
    public const string CertificateMissingExpiry = "CERTIFICATE_MISSING_EXPIRY";
    public const string CertificateNoExpiryNotAllowed = "CERTIFICATE_NO_EXPIRY_NOT_ALLOWED";

    public static EligibilityEvaluation Evaluate(
        EquipmentLifecycleStatus lifecycle, EquipmentTechnicalStatus technical, DateTimeOffset useFrom, DateTimeOffset useTo,
        IReadOnlyCollection<RequirementFact> requirements, IReadOnlyCollection<CertificateFact> certificates)
    {
        if (useTo <= useFrom) throw new ArgumentException("useTo phải sau useFrom.", nameof(useTo));

        var reasons = new List<EligibilityReason>();
        var undetermined = false;
        var usedRequirements = new Dictionary<Guid, RequirementFact>();
        var usedCertificates = new Dictionary<Guid, CertificateFact>();

        if (lifecycle != EquipmentLifecycleStatus.Active)
            reasons.Add(new(EquipmentNotActive, Texts.F("Thiết bị đang ở trạng thái vòng đời {0}, không được sử dụng.", lifecycle)));
        if (technical != EquipmentTechnicalStatus.Operational)
            reasons.Add(new(EquipmentNotOperational, Texts.F("Tình trạng kỹ thuật {0}: thiết bị chưa sẵn sàng sử dụng dù giấy còn hạn.", technical)));

        // Đoạn thời gian: cắt tại mọi mốc đầu/cuối của phiên bản yêu cầu nằm trong khoảng sử dụng.
        var cuts = requirements.SelectMany(r => new[] { (DateTimeOffset?)r.FromAt, r.UntilAt })
            .Where(t => t is { } x && x > useFrom && x < useTo).Select(t => t!.Value)
            .Append(useFrom).Append(useTo).Distinct().Order().ToList();

        // Yêu cầu áp dụng theo loại cho từng đoạn → gom đoạn liên tiếp cùng một yêu cầu.
        var spans = new List<(RequirementFact Requirement, DateTimeOffset From, DateTimeOffset To)>();
        for (var i = 0; i < cuts.Count - 1; i++)
        {
            var (from, to) = (cuts[i], cuts[i + 1]);
            var applicable = Enum.GetValues<EquipmentRequirementKind>()
                .Select(kind => Applicable(requirements, kind, from))
                .OfType<RequirementFact>()
                .ToList();

            if (applicable.Count == 0)
            {
                undetermined = true;
                reasons.Add(new(RequirementsNotConfigured,
                    Texts.T("Chưa cấu hình bộ yêu cầu giấy cho thiết bị hoặc nhóm thiết bị trong khoảng này: chưa xác định, không được coi là miễn giấy."),
                    From: from, To: to));
                continue;
            }

            foreach (var requirement in applicable)
            {
                usedRequirements[requirement.Id] = requirement;
                var last = spans.FindLastIndex(s => s.Requirement.Kind == requirement.Kind);
                if (last >= 0 && spans[last].Requirement.Id == requirement.Id && spans[last].To == from)
                    spans[last] = spans[last] with { To = to };
                else
                    spans.Add((requirement, from, to));
            }
        }

        foreach (var (requirement, from, to) in spans.Where(s => s.Requirement.IsRequired))
        {
            var kind = CertificateKindOf(requirement.Kind);
            var candidates = certificates.Where(c => c.Kind == kind && Overlaps(c, from, to)).ToList();
            var usable = new List<CertificateFact>();
            var rejected = new List<EligibilityReason>();

            foreach (var certificate in candidates)
            {
                var problem = Problem(certificate, requirement);
                if (problem is null) usable.Add(certificate);
                else rejected.Add(problem);
            }

            var gaps = Gaps(usable, from, to);
            foreach (var certificate in usable.Where(c => Overlaps(c, from, to))) usedCertificates[certificate.Id] = certificate;
            if (gaps.Count == 0) continue;

            foreach (var (gapFrom, gapTo) in gaps)
                reasons.Add(new(CertificateGap,
                    Texts.F("Yêu cầu {0} (phiên bản {1}) không có giấy hợp lệ phủ khoảng này.", requirement.Kind, requirement.VersionNumber),
                    requirement.Kind.ToString(), requirement.Id, From: gapFrom, To: gapTo));
            reasons.AddRange(rejected);
        }

        var result = undetermined ? EquipmentEligibilityLogResult.Undetermined
            : reasons.Count > 0 ? EquipmentEligibilityLogResult.Not_Eligible
            : EquipmentEligibilityLogResult.Eligible;
        return new EligibilityEvaluation(result, reasons, usedRequirements.Values.ToList(), usedCertificates.Values.ToList());
    }

    /// <summary>Hai enum sinh riêng cho hai bảng nhưng cùng danh mục loại (FR-EQC-002).</summary>
    public static EquipmentCertificateKind CertificateKindOf(EquipmentRequirementKind kind) => kind switch
    {
        EquipmentRequirementKind.Inspection => EquipmentCertificateKind.Inspection,
        EquipmentRequirementKind.Calibration => EquipmentCertificateKind.Calibration,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>D07: theo thiết bị ghi đè theo nhóm cùng loại; phiên bản cùng đích + loại không chồng nhau.</summary>
    private static RequirementFact? Applicable(IReadOnlyCollection<RequirementFact> requirements, EquipmentRequirementKind kind, DateTimeOffset at)
    {
        var effective = requirements.Where(r => r.Kind == kind && r.FromAt <= at && (r.UntilAt is null || at < r.UntilAt)).ToList();
        return effective.Where(r => r.EquipmentLevel).MaxBy(r => r.VersionNumber)
               ?? effective.Where(r => !r.EquipmentLevel).MaxBy(r => r.VersionNumber);
    }

    /// <summary>Vì sao một giấy không được tính (FR-EQC-003..006, FR-EQC-008, BR-EQC-04); null = được tính.</summary>
    private static EligibilityReason? Problem(CertificateFact c, RequirementFact requirement)
    {
        EligibilityReason R(string code, string message) =>
            new(code, Texts.F("Giấy {0}: {1}", c.Number, message), c.Kind.ToString(), requirement.Id, c.Id, c.FromAt, c.UntilAt);

        if (c.Lifecycle == EquipmentCertificateLifecycleStatus.Revoked) return R(CertificateRevoked, Texts.T("đã bị thu hồi hoặc đình chỉ."));
        if (c.Verification != EquipmentCertificateVerificationStatus.Verified) return R(CertificateNotVerified, Texts.T("chưa được xác minh đạt."));
        if (c.Acceptance != EquipmentCertificateAcceptanceResult.Accepted) return R(CertificateNotAccepted, Texts.T("kết quả chưa được chấp nhận."));
        if (c.Lifecycle != EquipmentCertificateLifecycleStatus.Active) return R(CertificateNotApproved, Texts.T("chưa được phê duyệt nội bộ."));
        if (c.ScopeCount == 0) return R(CertificateNoScope, Texts.T("thiếu phạm vi thông số."));
        if (c.NoExpiry && requirement.ExpiryRequired) return R(CertificateNoExpiryNotAllowed, Texts.T("khai báo không thời hạn nhưng yêu cầu bắt buộc có hạn."));
        if (c.UntilAt is null && !c.NoExpiry) return R(CertificateMissingExpiry, Texts.T("thiếu ngày hết hiệu lực (không được coi là vô thời hạn)."));
        return null;
    }

    private static bool Overlaps(CertificateFact c, DateTimeOffset from, DateTimeOffset to) =>
        c.FromAt < to && (c.UntilAt is null || c.UntilAt > from);

    /// <summary>Các khoảng trong [from, to) không được hợp các khoảng hiệu lực phủ (biên loại trừ ở cuối).</summary>
    public static IReadOnlyList<(DateTimeOffset From, DateTimeOffset To)> Gaps(IEnumerable<CertificateFact> usable, DateTimeOffset from, DateTimeOffset to)
    {
        var gaps = new List<(DateTimeOffset, DateTimeOffset)>();
        var cursor = from;
        foreach (var c in usable.Where(c => Overlaps(c, from, to)).OrderBy(c => c.FromAt))
        {
            if (c.FromAt > cursor) gaps.Add((cursor, c.FromAt));
            if (c.UntilAt is null) return gaps;
            if (c.UntilAt > cursor) cursor = c.UntilAt.Value;
            if (cursor >= to) return gaps;
        }
        if (cursor < to) gaps.Add((cursor, to));
        return gaps;
    }
}
