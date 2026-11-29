using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Web.Http;
using Ems.BuildingBlocks.Web.Modules;
using Ems.Modules.Platform.Application.Policies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Ems.Modules.Platform.Infrastructure;

public sealed record SaveWorkflowPolicyRequest(string ResourceType, string Mode, int? MaxLevels);

/// <summary>Chế độ trình duyệt theo loại hồ sơ (chốt 2026-11-28, ADR-0010).</summary>
internal static class WorkflowPolicyEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        var g = api.MapResource("Workflow_Policy", "SYS");

        g.MapGet("/", async (ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListWorkflowPoliciesQuery(), ct)).ToOk(http))
            .Produces<WorkflowPoliciesDto>()
            .WithSummary("Chế độ duyệt của các loại hồ sơ đã cấu hình + công tắc chung");

        g.MapPut("/", async (SaveWorkflowPolicyRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
            {
                // If-Match bắt buộc khi loại hồ sơ đã có dòng cấu hình (máy chủ báo lỗi nếu thiếu); dòng mới thì không cần.
                byte[]? version = null;
                if (!string.IsNullOrWhiteSpace(http.Request.Headers.IfMatch.ToString()))
                {
                    var read = ETag.ReadIfMatch(http.Request);
                    if (read.IsFailure) return ProblemFactory.ToResult(http, read.Error);
                    version = read.Value;
                }
                var result = await sender.Send(new SaveWorkflowPolicyCommand(body.ResourceType, body.Mode, body.MaxLevels, version), ct);
                return result.IsFailure ? ProblemFactory.ToResult(http, result.Error) : Results.Ok(result.Value);
            })
            .Produces<WorkflowPolicyRowDto>()
            .WithSummary("Đặt chế độ duyệt cho một loại hồ sơ: Workflow (có thể tối đa 1–3 cấp) hoặc Off (trình là duyệt ngay)");

        g.MapGet("/Effective", async ([FromQuery(Name = "Resource_Type")] string resourceType, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GetEffectiveWorkflowPolicyQuery(resourceType), ct)).ToOk(http))
            .Produces<EffectiveWorkflowPolicyDto>()
            .WithSummary("Chế độ duyệt đang áp dụng cho loại hồ sơ + chế độ trình ký văn bản (để giao diện đổi nút)");
    }
}
