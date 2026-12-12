using Ems.SharedKernel.Domain;
using Ems.SharedKernel.Time;

namespace Ems.Modules.Asset.Domain;

/// <summary>
/// Yêu cầu giấy theo nhóm thiết bị HOẶC theo thiết bị cá thể, có phiên bản và khoảng áp dụng [From, To) theo ngày giờ Việt Nam
/// (FR-EQC-001, BR-EQC-01, ERD18). Phiên bản đã tạo không sửa nội dung; phiên bản mới cùng đích + loại tự đóng phiên bản trước.
/// D07 (chốt 2026-11-11): yêu cầu theo cá thể ghi đè yêu cầu theo nhóm cùng loại; <see cref="IsRequired"/> = false là miễn giấy
/// được cấu hình (cần quyền riêng); không có dòng nào áp dụng → Undetermined.
/// </summary>
public sealed partial class EquipmentRequirement
{
    public static EquipmentRequirement Create(Guid companyId, Guid? equipmentTypeId, Guid? equipmentId, EquipmentRequirementKind kind,
        string scope, bool isRequired, bool expiryRequired, int versionNumber, DateOnly effectiveFrom, DateOnly? effectiveTo, string basis)
    {
        Guard.Against(equipmentTypeId is null == equipmentId is null, AssetErrors.RequirementTargetInvalid);
        var period = DatePeriod.Create(effectiveFrom, effectiveTo);
        return new EquipmentRequirement
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            EquipmentTypeId = equipmentTypeId,
            EquipmentId = equipmentId,
            Kind = kind,
            Scope = Guard.Required(scope, "scope", 500),
            IsRequired = isRequired,
            ExpiryRequired = expiryRequired,
            VersionNumber = versionNumber < 1 ? throw new DomainException(AssetErrors.RequirementVersionOrder) : versionNumber,
            EffectiveFrom = period.From,
            EffectiveTo = period.To,
            Basis = Guard.Required(basis, "basis", 1000),
        };
    }

    public DatePeriod Period => DatePeriod.Create(EffectiveFrom, EffectiveTo);

    /// <summary>Đầu mút đã chuẩn hóa: 00:00 ngày bắt đầu (giờ Việt Nam).</summary>
    public DateTimeOffset FromAt => EmsTime.StartOfLocalDayUtc(EffectiveFrom);

    /// <summary>Đầu mút loại trừ: 00:00 ngày kết thúc áp dụng; null = chưa kết thúc.</summary>
    public DateTimeOffset? UntilAt => EffectiveTo is { } to ? EmsTime.StartOfLocalDayUtc(to) : null;

    /// <summary>Kết thúc áp dụng (chỉ rút ngắn) – khi có phiên bản mới hoặc bỏ yêu cầu.</summary>
    public void EndOn(DateOnly effectiveTo)
    {
        Guard.Against(effectiveTo <= EffectiveFrom || (EffectiveTo is { } current && effectiveTo > current), AssetErrors.RequirementEndInvalid);
        EffectiveTo = effectiveTo;
    }
}

/// <summary>
/// Giấy kiểm định hoặc hiệu chuẩn từng kỳ (FR-EQC-002..008, SQ05, AC04).
/// <code>
/// Vòng đời:   Draft ─(Verify đạt + trình duyệt nội bộ API-EQC-05)→ Active ─(Revoke API-EQC-09)→ Revoked
/// Xác minh:   Pending → Verified | Needs_Info | Rejected  (sửa nháp → quay về Pending)
/// </code>
/// Ngày trên giấy và thời điểm chuẩn hóa lưu riêng (FR-EQC-004). D16 (chốt 2026-11-11): giấy chỉ ghi ngày có hiệu lực
/// [00:00 Valid_From, 00:00 ngày sau Valid_To) giờ Asia/Ho_Chi_Minh; giấy ghi thời điểm dùng đúng thời điểm đó.
/// Gia hạn/thực hiện lại là hồ sơ mới liên kết kỳ trước, không kéo dài giấy cũ (FR-EQC-007, FR-EQC-012).
/// </summary>
public sealed partial class EquipmentCertificate
{
    private static readonly StateMachine<EquipmentCertificateLifecycleStatus> Lifecycle =
        new StateMachine<EquipmentCertificateLifecycleStatus>("EQC_CERTIFICATE")
            .Allow(EquipmentCertificateLifecycleStatus.Draft, EquipmentCertificateLifecycleStatus.Active, EquipmentCertificateLifecycleStatus.Cancelled)
            .Allow(EquipmentCertificateLifecycleStatus.Active, EquipmentCertificateLifecycleStatus.Revoked);

    /// <summary>C11: kết luận xác minh từ chối hoặc không chấp nhận kết quả – giấy không mở quyền sử dụng, cần lập xử lý.</summary>
    public bool IsRejectedOrNotAccepted =>
        VerificationStatus == EquipmentCertificateVerificationStatus.Rejected || AcceptanceResult == EquipmentCertificateAcceptanceResult.Not_Accepted;

    /// <summary>
    /// B8 (rà soát 2026-12-11): hủy nháp đã bị từ chối/không chấp nhận (không xóa – hồ sơ giữ để tra cứu, không tham gia đánh giá).
    /// Nháp chưa có kết luận từ chối không hủy được (sửa và xác minh lại).
    /// </summary>
    public void Cancel()
    {
        EnsureDraft();
        Guard.Against(!IsRejectedOrNotAccepted, AssetErrors.CertificateNotRejected);
        LifecycleStatus = Lifecycle.Move(LifecycleStatus, EquipmentCertificateLifecycleStatus.Cancelled);
    }

    /// <summary>C10: thu hồi giấy → báo người đã đặt lịch dùng thiết bị (lịch chưa kết thúc).</summary>
    public void RaiseBookingHoldersAlert(IReadOnlyList<EquipmentBookingHolder> holders, string reason)
    {
        if (holders.Count > 0) Raise(new EquipmentBookingsAffected(EquipmentId, "Certificate_Revoked", Id, holders, reason));
    }

    public static EquipmentCertificate Create(Guid companyId, Guid equipmentId, Guid? previousCertificateId, CertificateContent content)
    {
        var certificate = new EquipmentCertificate
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            EquipmentId = Guard.Required(equipmentId, "equipmentId"),
            LifecycleStatus = EquipmentCertificateLifecycleStatus.Draft,
        };
        certificate.Apply(previousCertificateId, content);
        return certificate;
    }

    public bool IsDraft => LifecycleStatus == EquipmentCertificateLifecycleStatus.Draft;

    public bool IsVerifiedAndAccepted =>
        VerificationStatus == EquipmentCertificateVerificationStatus.Verified && AcceptanceResult == EquipmentCertificateAcceptanceResult.Accepted;

    /// <summary>Thời hạn đủ thông tin: có thời điểm kết thúc, hoặc khai báo không thời hạn (FR-EQC-005).</summary>
    public bool HasCompleteValidity => ValidUntilAt is not null || NoExpiry;

    public void Update(Guid? previousCertificateId, CertificateContent content)
    {
        EnsureDraft();
        Apply(previousCertificateId, content);
    }

    /// <summary>Nháp bị thay đổi (nội dung, phạm vi, tệp) thì kết luận xác minh trước đó không còn giá trị (BR-WF-01).</summary>
    public void EnsureDraftAndResetVerification()
    {
        EnsureDraft();
        ResetVerification();
    }

    public void EnsureDraft() => Guard.Against(!IsDraft, AssetErrors.CertificateNotDraft);

    /// <summary>
    /// CL08 <c>Equipment_Certificate_Verify()</c>, API-EQC-08, SQ05: người duyệt kỹ thuật kết luận. Verified cần có phạm vi và tệp
    /// (FR-EQC-003, FR-EQC-006) và một kết luận chấp nhận/không chấp nhận; Needs_Info/Rejected giữ chờ bổ sung hoặc từ chối.
    /// </summary>
    public void Verify(Guid reviewerUserId, EquipmentCertificateVerificationStatus status, EquipmentCertificateAcceptanceResult acceptance,
        int scopeCount, int documentCount)
    {
        EnsureDraft();
        var valid = status switch
        {
            EquipmentCertificateVerificationStatus.Verified => acceptance != EquipmentCertificateAcceptanceResult.Pending,
            EquipmentCertificateVerificationStatus.Needs_Info or EquipmentCertificateVerificationStatus.Rejected =>
                acceptance != EquipmentCertificateAcceptanceResult.Accepted,
            _ => false,
        };
        Guard.Against(!valid, AssetErrors.VerificationDecisionInvalid);
        Guard.Against(status == EquipmentCertificateVerificationStatus.Verified && (scopeCount == 0 || documentCount == 0),
            AssetErrors.CertificateIncompleteForVerify);

        VerificationStatus = status;
        AcceptanceResult = acceptance;
        ReviewerUserId = Guard.Required(reviewerUserId, "reviewerUserId");
    }

    /// <summary>Điều kiện trình phê duyệt nội bộ (FR-EQC-006, UAT-X-007).</summary>
    public void EnsureReadyForApproval()
    {
        EnsureDraft();
        Guard.Against(!HasCompleteValidity, AssetErrors.CertificateMissingExpiry);
        Guard.Against(!IsVerifiedAndAccepted, AssetErrors.CertificateNotAccepted);
    }

    /// <summary>Phê duyệt nội bộ xong → Active (tham gia đánh giá từ Valid_From_At – BR-EQC-05).</summary>
    public void Activate()
    {
        EnsureReadyForApproval();
        LifecycleStatus = Lifecycle.Move(LifecycleStatus, EquipmentCertificateLifecycleStatus.Active);
    }

    /// <summary>FR-EQC-008: thu hồi/đình chỉ có hiệu lực cho lần kiểm tra kế tiếp. Lý do, người, thời điểm ghi Audit_Log.</summary>
    public void Revoke() => LifecycleStatus = Lifecycle.Move(LifecycleStatus, EquipmentCertificateLifecycleStatus.Revoked);

    private void ResetVerification()
    {
        VerificationStatus = EquipmentCertificateVerificationStatus.Pending;
        AcceptanceResult = EquipmentCertificateAcceptanceResult.Pending;
        ReviewerUserId = null;
    }

    private void Apply(Guid? previousCertificateId, CertificateContent content)
    {
        PreviousCertificateId = previousCertificateId;
        Kind = content.Kind;
        Number = Guard.Required(content.Number, "number", 150);
        Issuer = Guard.Required(content.Issuer, "issuer", 300);
        PerformedDate = content.PerformedDate;
        IssuedDate = content.IssuedDate;
        TimeBasis = content.TimeBasis;
        NoExpiry = content.NoExpiry;

        if (content.TimeBasis == EquipmentCertificateTimeBasis.Date_Only)
        {
            if (content.ValidFrom is not { } from) throw new DomainException(AssetErrors.CertificateValidFromRequired);
            Guard.Against(content.ValidTo is { } to && to < from, AssetErrors.CertificateValidityInvalid);
            ValidFrom = from;
            ValidTo = content.ValidTo;
            ValidFromAt = EmsTime.StartOfLocalDayUtc(from);
            // D16: hết ngày Valid_To theo giờ Việt Nam = đầu ngày kế tiếp (đầu mút loại trừ).
            ValidUntilAt = content.ValidTo is { } end ? EmsTime.StartOfLocalDayUtc(end.AddDays(1)) : null;
        }
        else
        {
            if (content.ValidFromAt is not { } fromAt) throw new DomainException(AssetErrors.CertificateValidFromRequired);
            Guard.Against(content.ValidUntilAt is { } untilAt && untilAt <= fromAt, AssetErrors.CertificateValidityInvalid);
            ValidFromAt = fromAt.ToUniversalTime();
            ValidUntilAt = content.ValidUntilAt?.ToUniversalTime();
            ValidFrom = EmsTime.ToLocalDate(fromAt);
            // Ngày cuối còn hiệu lực = ngày (giờ Việt Nam) của thời điểm ngay trước đầu mút loại trừ.
            ValidTo = content.ValidUntilAt is { } until ? EmsTime.ToLocalDate(until.AddTicks(-1)) : null;
        }

        Guard.Against(NoExpiry && ValidUntilAt is not null, AssetErrors.CertificateNoExpiryWithEnd);
        ResetVerification();
    }
}

/// <summary>Nội dung giấy nhập từ người dùng; theo <see cref="TimeBasis"/> chỉ dùng cặp ngày hoặc cặp thời điểm.</summary>
public sealed record CertificateContent(
    EquipmentCertificateKind Kind, string Number, string Issuer, DateOnly PerformedDate, DateOnly IssuedDate,
    EquipmentCertificateTimeBasis TimeBasis, DateOnly? ValidFrom, DateOnly? ValidTo,
    DateTimeOffset? ValidFromAt, DateTimeOffset? ValidUntilAt, bool NoExpiry);

/// <summary>Phạm vi thông số và giới hạn được chấp nhận trên giấy (FR-EQC-003). Chỉ thêm/sửa khi giấy còn nháp.</summary>
public sealed partial class EquipmentCertificateScope
{
    public static EquipmentCertificateScope Create(Guid companyId, Guid certificateId, string parameter, string? range, string? unit, string assessment) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            EquipmentCertificateId = Guard.Required(certificateId, "certificateId"),
            Parameter = Guard.Required(parameter, "parameter", 200),
            Range = Guard.Optional(range, "range", 300),
            Unit = Guard.Optional(unit, "unit", 50),
            Assessment = Guard.Required(assessment, "assessment", 500),
        };

    /// <summary>Chỉ gọi khi giấy còn nháp (tầng ứng dụng kiểm tra qua giấy cha).</summary>
    public void Update(string parameter, string? range, string? unit, string assessment)
    {
        Parameter = Guard.Required(parameter, "parameter", 200);
        Range = Guard.Optional(range, "range", 300);
        Unit = Guard.Optional(unit, "unit", 50);
        Assessment = Guard.Required(assessment, "assessment", 500);
    }
}

/// <summary>Phiên bản tệp bằng chứng đã xác nhận (Document_Version bất biến – SQ05). Bảng chỉ thêm.</summary>
public sealed partial class EquipmentCertificateDocument
{
    public static EquipmentCertificateDocument Create(Guid companyId, Guid certificateId, Guid documentVersionId) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            EquipmentCertificateId = Guard.Required(certificateId, "certificateId"),
            DocumentVersionId = Guard.Required(documentVersionId, "documentVersionId"),
        };
}

/// <summary>Kết quả đánh giá tại giao dịch (CL08 <c>Equipment_Record_Evidence()</c>, BR-EQC-06). Bảng chỉ thêm.</summary>
public sealed partial class EquipmentEligibilityLog
{
    public static EquipmentEligibilityLog Create(Guid companyId, Guid equipmentId, Guid? bookingId, DateTimeOffset evaluatedAt,
        DateTimeOffset useFrom, DateTimeOffset useTo, EquipmentEligibilityLogResult result, string reasons, string evidenceSnapshot) =>
        new()
        {
            CompanyId = Guard.Required(companyId, "companyId"),
            EquipmentId = Guard.Required(equipmentId, "equipmentId"),
            EquipmentBookingId = bookingId,
            EvaluatedAt = evaluatedAt,
            UseFrom = useFrom,
            UseTo = useTo,
            Result = result,
            Reasons = reasons,
            EvidenceSnapshot = evidenceSnapshot,
        };
}
