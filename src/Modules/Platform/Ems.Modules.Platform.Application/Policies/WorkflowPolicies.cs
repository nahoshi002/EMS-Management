using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Settings;
using Ems.BuildingBlocks.Application.Validation;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.Platform.Domain;
using Ems.SharedKernel.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Platform.Application.Policies;

// Cấu hình bật/tắt trình duyệt (chốt 2026-11-28, ADR-0010): công tắc chung Workflow:GlobalMode + chế độ từng loại hồ sơ (Workflow_Policy).

/// <summary>Chế độ đang áp dụng cho một loại hồ sơ.</summary>
internal sealed class WorkflowPolicyResolver(IPlatformDbContext db, ISettingsReloader settings)
{
    public bool GlobalOff => string.Equals(settings.Current(WorkflowSettingKeys.GlobalMode), "Off", StringComparison.OrdinalIgnoreCase);

    public async Task<WorkflowPolicyInfo> GetAsync(string resourceType, CancellationToken cancellationToken)
    {
        if (GlobalOff) return new WorkflowPolicyInfo(false, null, GlobalOff: true);
        var policy = await db.WorkflowPolicies.AsNoTracking().FirstOrDefaultAsync(p => p.ResourceType == resourceType, cancellationToken);
        return policy is null
            ? new WorkflowPolicyInfo(true, null, false)
            : new WorkflowPolicyInfo(policy.Mode == WorkflowPolicyMode.Workflow, policy.MaxLevels, false);
    }

    /// <summary>Giữ N nhóm bước đầu (theo thứ tự) – "tối đa N cấp".</summary>
    public static IReadOnlyList<WorkflowStep> Limit(IReadOnlyList<WorkflowStep> steps, int? maxLevels)
    {
        if (maxLevels is not { } n) return steps;
        var orders = steps.Select(s => s.Order).Distinct().Order().Take(n).ToHashSet();
        return steps.Where(s => orders.Contains(s.Order)).ToList();
    }
}

public sealed record WorkflowPolicyRowDto(string ResourceType, string Mode, int? MaxLevels, string? RowVersion);

public sealed record WorkflowPoliciesDto(bool GlobalOff, IReadOnlyList<WorkflowPolicyRowDto> Policies);

/// <summary>Chế độ đang áp dụng cho người dùng (đổi nhãn nút Trình → Xác nhận, ẩn bước ký) – không lộ cấu hình khác.</summary>
public sealed record EffectiveWorkflowPolicyDto(string ResourceType, bool ApprovalEnabled, int? MaxLevels, bool GlobalOff, string DocumentSigningMode);

[RequirePermission(PlatformPermissions.Definition.Read)]
public sealed record ListWorkflowPoliciesQuery : IQuery<WorkflowPoliciesDto>;

/// <summary>Đặt chế độ cho một loại hồ sơ. <paramref name="RowVersion"/> null khi loại đó chưa có dòng cấu hình.</summary>
[RequirePermission(PlatformPermissions.Definition.Manage)]
public sealed record SaveWorkflowPolicyCommand(string ResourceType, string Mode, int? MaxLevels, byte[]? RowVersion) : ICommand<WorkflowPolicyRowDto>;

[AllowAuthenticated]
public sealed record GetEffectiveWorkflowPolicyQuery(string ResourceType) : IQuery<EffectiveWorkflowPolicyDto>;

internal sealed class SaveWorkflowPolicyValidator : AbstractValidator<SaveWorkflowPolicyCommand>
{
    public SaveWorkflowPolicyValidator()
    {
        RuleFor(x => x.ResourceType).RequiredText(100);
        RuleFor(x => x.Mode).IsEnumName(typeof(WorkflowPolicyMode), caseSensitive: true);
        RuleFor(x => x.MaxLevels).InclusiveBetween(1, WorkflowPolicy.MaxLevelLimit).When(x => x.MaxLevels is not null);
    }
}

internal sealed class WorkflowPolicyHandlers(IPlatformDbContext db, ICurrentUser currentUser, WorkflowPolicyResolver resolver,
    WorkflowSubmission submission, ISettingsReloader settings) :
    IQueryHandler<ListWorkflowPoliciesQuery, WorkflowPoliciesDto>,
    ICommandHandler<SaveWorkflowPolicyCommand, WorkflowPolicyRowDto>,
    IQueryHandler<GetEffectiveWorkflowPolicyQuery, EffectiveWorkflowPolicyDto>
{
    public async Task<Result<WorkflowPoliciesDto>> Handle(ListWorkflowPoliciesQuery query, CancellationToken cancellationToken)
    {
        var rows = await db.WorkflowPolicies.AsNoTracking().OrderBy(p => p.ResourceType)
            .Select(p => new WorkflowPolicyRowDto(p.ResourceType, p.Mode.ToString(), p.MaxLevels, Convert.ToBase64String(p.RowVersion)))
            .ToListAsync(cancellationToken);
        return new WorkflowPoliciesDto(resolver.GlobalOff, rows);
    }

    public async Task<Result<WorkflowPolicyRowDto>> Handle(SaveWorkflowPolicyCommand command, CancellationToken cancellationToken)
    {
        var type = command.ResourceType.Trim();
        if (submission.Resource(type) is null) return PlatformErrors.ResourceTypeNotSupported(type);
        var mode = Enum.Parse<WorkflowPolicyMode>(command.Mode);
        var policy = await db.WorkflowPolicies.FirstOrDefaultAsync(p => p.ResourceType == type, cancellationToken);
        if (policy is null)
        {
            policy = WorkflowPolicy.Create(currentUser.CompanyId, type, mode, command.MaxLevels);
            db.WorkflowPolicies.Add(policy);
        }
        else
        {
            if (command.RowVersion is null) return CommonErrors.IfMatchRequired;
            var version = db.CheckAndTrackVersion(policy, command.RowVersion);
            if (version.IsFailure) return version.Error;
            policy.Change(mode, command.MaxLevels);
        }
        await db.SaveChangesAsync(cancellationToken);
        return new WorkflowPolicyRowDto(policy.ResourceType, policy.Mode.ToString(), policy.MaxLevels, Convert.ToBase64String(policy.RowVersion));
    }

    public async Task<Result<EffectiveWorkflowPolicyDto>> Handle(GetEffectiveWorkflowPolicyQuery query, CancellationToken cancellationToken)
    {
        var type = query.ResourceType.Trim();
        if (submission.Resource(type) is null) return CommonErrors.NotFound(type);
        var policy = await resolver.GetAsync(type, cancellationToken);
        return new EffectiveWorkflowPolicyDto(type, policy.ApprovalEnabled, policy.MaxLevels, policy.GlobalOff,
            WorkflowSettingKeys.SigningMode(settings.Current(WorkflowSettingKeys.DocumentSigningMode)));
    }
}
