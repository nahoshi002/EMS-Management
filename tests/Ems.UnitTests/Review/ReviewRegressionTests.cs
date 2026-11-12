using System.Text.Json;
using Ems.BuildingBlocks.Web.Http;
using Ems.Modules.Communication.Domain;
using Ems.Modules.Organization.Application.Departments;
using Ems.Modules.Platform.Application.Instances;
using Ems.Modules.Platform.Domain;
using Ems.SharedKernel.Domain;
using Ems.UnitTests.Support;

namespace Ems.UnitTests.Review;

/// <summary>Hồi quy cho các lỗi tìm thấy khi rà soát toàn dự án (2026-11-12) – mỗi test ghi mã yêu cầu liên quan.</summary>
public sealed class ReviewRegressionTests : IDisposable
{
    private readonly TestApp _app = new();

    /// <summary>NFR-TIME-001: thời điểm gửi lên API phải có múi giờ; không có thì 400 thay vì đọc theo múi giờ máy chủ.</summary>
    [Theory]
    [InlineData("\"2026-11-10T07:58:00+07:00\"", true)]
    [InlineData("\"2026-11-10T00:58:00Z\"", true)]
    [InlineData("\"2026-11-10T07:58:00\"", false)]
    [InlineData("\"2026-11-10\"", false)]
    public void NFR_TIME_001_api_timestamps_require_an_explicit_offset(string json, bool accepted)
    {
        var options = new JsonSerializerOptions { Converters = { new StrictDateTimeOffsetConverter() } };
        if (accepted) Assert.Equal(new DateTimeOffset(2026, 11, 10, 0, 58, 0, TimeSpan.Zero), JsonSerializer.Deserialize<DateTimeOffset>(json, options));
        else Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<DateTimeOffset?>(json, options));
    }

    /// <summary>SQ08: đối soát chỉ áp cho thư Unknown (hoặc ghi phát/trả lại cho thư nhà cung cấp đã nhận) – không can thiệp thư đang xếp hàng.</summary>
    [Fact]
    public void SQ08_reconcile_only_applies_to_unknown_or_provider_accepted_messages()
    {
        var queued = EmailMessage.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Tiêu đề", "<p>Nội dung</p>", null, DateTimeOffset.UtcNow);
        Assert.Throws<DomainException>(() => queued.Reconcile(EmailMessageStatus.Accepted_By_Provider, 1, DateTimeOffset.UtcNow));
        queued.BeginSending();
        Assert.Throws<DomainException>(() => queued.Reconcile(EmailMessageStatus.Failed, 1, DateTimeOffset.UtcNow));
        queued.MarkUnknown();
        queued.Reconcile(EmailMessageStatus.Accepted_By_Provider, 1, DateTimeOffset.UtcNow);
        queued.Reconcile(EmailMessageStatus.Delivered, 1, DateTimeOffset.UtcNow); // AC14: sự kiện phát sau khi nhà cung cấp nhận
        Assert.Equal(EmailMessageStatus.Delivered, queued.Status);
    }

    /// <summary>API-SYS-02: loại hồ sơ có lệnh trình riêng của phân hệ (quyền Submit theo phạm vi…) không đi vòng qua API chung.</summary>
    [Fact]
    public async Task API_SYS_02_generic_submit_is_refused_for_types_with_their_own_submit_command()
    {
        var department = (await _app.Send(new CreateDepartmentCommand("KN", "Khoa mới", null, null, new DateOnly(2026, 12, 1), null, null))).Value.Id;
        var created = await _app.Send(new CreateWorkflowInstanceCommand("Department", department));
        Assert.Equal("WORKFLOW_RESOURCE_TYPE_NOT_SUPPORTED", created.Error.Code);
        Assert.Equal(0, await _app.Sys(db => Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.CountAsync(db.WorkflowInstances)));
    }

    /// <summary>BR-INT-01: dòng tích hợp kẹt Processing quá hạn được đưa vào đối soát; còn mới thì vẫn báo đang xử lý.</summary>
    [Fact]
    public void BR_INT_01_stale_processing_rows_become_reconcilable()
    {
        var message = IntegrationMessage.Start(Guid.NewGuid(), "BANK", "E-1", IntegrationMessageDirection.Inbound, new string('a', 64));
        var created = message.CreatedAt;
        Assert.False(message.IsStaleProcessing(created.AddMinutes(1)));
        Assert.True(message.IsStaleProcessing(created + IntegrationMessage.ProcessingStaleAfter));
    }

    public void Dispose() => _app.Dispose();
}
