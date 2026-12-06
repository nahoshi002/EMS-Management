using Ems.Modules.TimeAttendance.Domain;
using Ems.SharedKernel.Domain;

namespace Ems.UnitTests.TimeAttendance;

/// <summary>
/// Chấm công khuôn mặt (bước 5 – chủ dự án chốt 2026-12-06): quy tắc thuần của bảng ca kiểm thử F2–F5, F12, F13 và thử thách dùng một lần (F4).
/// </summary>
public sealed class FacePunchRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 1, 0, 0, TimeSpan.Zero);

    private static float[] Vec(params float[] head)
    {
        var v = new float[128];
        Array.Copy(head, v, head.Length);
        return v;
    }

    private static FaceImageResult Face(float[] embedding, double yaw) => new(FaceImageStatus.Ok, new AnalyzedFace(embedding, yaw, 200));

    private static readonly float[] Me = Vec(1, 0, 0);
    private static readonly float[] MeTurned = Vec(0.8f, 0.6f, 0); // cos ≈ 0,8 với ảnh thẳng
    private static readonly float[] Other = Vec(0, 0, 1);

    [Fact]
    public void F2_matched_when_front_matches_and_challenge_passes()
    {
        var (result, score) = FaceRules.Evaluate([Me], Face(Me, 0.02), Face(MeTurned, 0.4), FaceDirections.Left, true, 0.363);
        Assert.Equal(MobilePunchFaceResult.Matched, result);
        Assert.Equal(1.0, score!.Value, 3);
    }

    [Fact]
    public void F3_mismatch_when_another_person()
    {
        var other = Vec(0.1f, 0, 1);
        var (result, score) = FaceRules.Evaluate([Me], Face(other, 0), Face(other, 0.4), FaceDirections.Left, true, 0.363);
        Assert.Equal(MobilePunchFaceResult.Mismatch, result);
        Assert.True(score < 0.363);
    }

    [Theory]
    [InlineData(FaceDirections.Left, -0.4)] // quay sai hướng
    [InlineData(FaceDirections.Right, 0.4)]
    [InlineData(FaceDirections.Left, 0.05)] // không quay đầu
    public void F4_liveness_failed_when_turn_is_wrong(string direction, double turnYaw)
    {
        var (result, _) = FaceRules.Evaluate([Me], Face(Me, 0), Face(MeTurned, turnYaw), direction, true, 0.363);
        Assert.Equal(MobilePunchFaceResult.Liveness_Failed, result);
    }

    [Fact]
    public void F4_liveness_failed_without_valid_challenge_or_with_side_photo_as_front_or_turn_of_other_person()
    {
        Assert.Equal(MobilePunchFaceResult.Liveness_Failed, FaceRules.Evaluate([Me], Face(Me, 0), Face(MeTurned, 0.4), null, true, 0.363).Result);
        Assert.Equal(MobilePunchFaceResult.Liveness_Failed, FaceRules.Evaluate([Me], Face(Me, 0.4), Face(MeTurned, 0.4), FaceDirections.Left, true, 0.363).Result);
        Assert.Equal(MobilePunchFaceResult.Liveness_Failed, FaceRules.Evaluate([Me], Face(Me, 0), Face(Other, 0.4), FaceDirections.Left, true, 0.363).Result);
        Assert.Equal(MobilePunchFaceResult.Liveness_Failed,
            FaceRules.Evaluate([Me], FaceImageResult.Fail(FaceImageStatus.NoFace), Face(MeTurned, 0.4), FaceDirections.Left, true, 0.363).Result);
    }

    [Fact]
    public void Challenge_can_be_turned_off_in_settings()
    {
        Assert.Equal(MobilePunchFaceResult.Matched, FaceRules.Evaluate([Me], Face(Me, 0.3), null, null, false, 0.363).Result);
    }

    [Fact]
    public void F5_not_enrolled_when_no_active_profile()
    {
        Assert.Equal(MobilePunchFaceResult.Not_Enrolled, FaceRules.Evaluate(null, Face(Me, 0), Face(MeTurned, 0.4), FaceDirections.Left, true, 0.363).Result);
        Assert.Equal(MobilePunchFaceResult.Not_Enrolled, FaceRules.Evaluate([], Face(Me, 0), null, null, false, 0.363).Result);
    }

    [Fact]
    public void Best_of_several_profile_vectors_is_used()
    {
        var (result, score) = FaceRules.Evaluate([Other, Me], Face(Me, 0), null, null, false, 0.363);
        Assert.Equal(MobilePunchFaceResult.Matched, result);
        Assert.Equal(1.0, score!.Value, 3);
    }

    [Fact]
    public void Vectors_round_trip_through_base64()
    {
        var encoded = FaceVectors.Encode([Me, MeTurned]);
        var decoded = FaceVectors.Decode(encoded);
        Assert.Equal(2, decoded.Count);
        Assert.Equal(Me, decoded[0]);
        Assert.Equal(MeTurned, decoded[1]);
    }

    [Fact]
    public void F12_profile_state_machine()
    {
        var profile = EmployeeFaceProfile.Enroll(Guid.NewGuid(), Guid.NewGuid(), [Me], "key", 0.8);
        Assert.Equal(EmployeeFaceProfileStatus.Pending, profile.Status);
        Assert.Throws<DomainException>(() => profile.Reject(Guid.NewGuid(), Now, " ")); // từ chối phải có lý do
        profile.Approve(Guid.NewGuid(), Now);
        Assert.True(profile.IsActive);
        Assert.Throws<DomainException>(() => profile.Approve(Guid.NewGuid(), Now)); // không duyệt lại
        Assert.Throws<DomainException>(() => profile.Reject(Guid.NewGuid(), Now, "x")); // đã dùng thì chỉ thu hồi
        profile.Revoke(Guid.NewGuid(), Now, "Rút đồng ý");
        Assert.Equal(EmployeeFaceProfileStatus.Revoked, profile.Status);
        Assert.Throws<DomainException>(() => profile.Approve(Guid.NewGuid(), Now)); // Revoked → Active trực tiếp bị chặn
        Assert.Throws<DomainException>(() => profile.Revoke(Guid.NewGuid(), Now, "lại"));
    }

    [Fact]
    public void F4_challenge_is_single_use_for_the_same_employee_purpose_and_time()
    {
        var employee = Guid.NewGuid();
        var challenge = FaceChallenge.Issue(Guid.NewGuid(), employee, FaceChallengePurpose.Punch, Now);
        Assert.Contains(challenge.Direction, new[] { FaceDirections.Left, FaceDirections.Right });
        Assert.Equal(64, challenge.Nonce.Length);
        Assert.True(challenge.Use(Guid.NewGuid(), FaceChallengePurpose.Punch, Now).IsFailure); // người khác
        Assert.True(challenge.Use(employee, FaceChallengePurpose.Enroll, Now).IsFailure); // sai mục đích
        Assert.True(challenge.Use(employee, FaceChallengePurpose.Punch, Now.AddSeconds(61)).IsFailure); // hết hạn
        Assert.True(challenge.Use(employee, FaceChallengePurpose.Punch, Now.AddSeconds(30)).IsSuccess);
        Assert.True(challenge.Use(employee, FaceChallengePurpose.Punch, Now.AddSeconds(31)).IsFailure); // dùng lại
    }

    [Fact]
    public void F13_outside_zone_and_face_mismatch_keep_both_reasons()
    {
        var punch = MobilePunch.Record(Guid.NewGuid(), Guid.NewGuid(), "evt-1", Now, null, new PunchLocation(16.5m, 107.6m, 10, false),
            new GeofenceMatch(null, 900, false, GeofenceMatch.OutsideZone), null);
        punch.FlagForReview(FaceReviewReasons.Mismatch);
        Assert.Equal(MobilePunchStatus.Pending_Review, punch.Status);
        Assert.Equal("Outside_Zone,Face_Mismatch", punch.ReviewReason);

        var inside = MobilePunch.Record(Guid.NewGuid(), Guid.NewGuid(), "evt-2", Now, null, new PunchLocation(16.5m, 107.6m, 10, false),
            new GeofenceMatch(null, 5, true, null), null);
        Assert.Equal(MobilePunchStatus.Accepted, inside.Status);
        inside.FlagForReview(FaceReviewReasons.NotEnrolled); // trong vùng nhưng chưa đăng ký mặt → chờ duyệt
        Assert.Equal(MobilePunchStatus.Pending_Review, inside.Status);
        Assert.Equal("Face_Not_Enrolled", inside.ReviewReason);
    }

    [Fact]
    public void Selfie_is_never_kept_for_matched_punches()
    {
        Assert.Null(MobilePunchFace.Record(Guid.NewGuid(), Guid.NewGuid(), MobilePunchFaceResult.Matched, 0.9, "key").SelfieKey);
        Assert.Equal("key", MobilePunchFace.Record(Guid.NewGuid(), Guid.NewGuid(), MobilePunchFaceResult.Mismatch, 0.1, "key").SelfieKey);
    }
}
