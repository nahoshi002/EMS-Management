using System.Globalization;
using System.Text.Json;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Settings;
using Ems.Modules.Security.Contracts;
using Ems.SharedKernel.Localization;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using FluentValidation;
using Microsoft.Extensions.Logging;

namespace Ems.Modules.Platform.Application.Assistant;

// Trợ lý AI (chốt 2026-12-10, ADR-0017): khung chat cho MỌI nhân viên (tài khoản nội bộ loại Employee), gọi Claude Messages API với công cụ CHỈ ĐỌC do EMS
// định nghĩa. Công cụ chạy bằng chính quyền của người hỏi (gửi lại truy vấn sẵn có qua ISender – đi qua bộ kiểm quyền và phạm vi như API thường), không có
// công cụ ghi, không gửi lương / CCCD / tài khoản ngân hàng / sinh trắc cho mô hình. Mỗi câu hỏi ghi Audit_Log (không lưu nội dung câu hỏi); giới hạn số câu
// mỗi người mỗi ngày (mặc định 50). Gọi Claude TRƯỚC khi ghi CSDL – không gọi hệ thống ngoài trong transaction (SQ00).

/// <summary>Khóa cấu hình trên màn Cấu hình hệ thống (nhóm "Trợ lý AI").</summary>
public static class AssistantSettings
{
    public const string Enabled = "Assistant:Enabled";
    public const string ApiKey = "Assistant:ApiKey";
    public const string Model = "Assistant:Model";
    public const string DailyLimit = "Assistant:DailyLimit";

    public const string DefaultModel = "claude-opus-5-5";
    public const int DefaultDailyLimit = 50;

    /// <summary>Mô hình cho phép chọn (chốt 2026-12-10: mặc định Claude Opus 5.5).</summary>
    public static readonly IReadOnlyList<string> Models = ["claude-opus-5-5", "claude-sonnet-5-5", "claude-haiku-5-5"];

    /// <summary>Số tin tối đa của một cuộc trò chuyện gửi lên (cũ hơn thì giao diện bỏ bớt).</summary>
    public const int MaxMessages = 20;
    public const int MaxUserChars = 4000;
    public const int MaxAssistantChars = 12000;

    /// <summary>Loại bản ghi Audit_Log của trợ lý: Resource_ID = người hỏi (đếm hạn mức theo chỉ mục Company + Resource).</summary>
    public const string AuditResource = "Assistant";
    public const string AuditAsk = "Assistant.Ask";
    public const string AuditFailed = "Assistant.Failed";
}

/// <summary>Cấu hình đang áp dụng (đọc mỗi lần – sửa trên màn hình có hiệu lực ngay).</summary>
public sealed class AssistantConfig(ISettingsReloader settings)
{
    public bool Switch => bool.TryParse(settings.Current(AssistantSettings.Enabled), out var on) && on;

    public string? ApiKey => settings.Current(AssistantSettings.ApiKey) is { Length: > 0 } key ? key.Trim() : null;

    /// <summary>Bật và có khóa API (A10: thiếu khóa → coi như tắt).</summary>
    public bool Enabled => Switch && ApiKey is not null;

    public string Model => settings.Current(AssistantSettings.Model) is { } m && AssistantSettings.Models.Contains(m) ? m : AssistantSettings.DefaultModel;

    public int DailyLimit => int.TryParse(settings.Current(AssistantSettings.DailyLimit), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)
        ? Math.Clamp(n, 1, 1000)
        : AssistantSettings.DefaultDailyLimit;
}

public static class AssistantErrors
{
    public static readonly Error Disabled = Error.Conflict("ASSISTANT_DISABLED",
        "Trợ lý AI đang tắt hoặc chưa cấu hình khóa API. Liên hệ quản trị hệ thống (Cấu hình hệ thống → Trợ lý AI).");

    public static readonly Error NotEmployee = Error.Forbidden("ASSISTANT_EMPLOYEES_ONLY", "Trợ lý AI chỉ dành cho tài khoản nhân viên.");

    public static Error LimitReached(int limit) => new Error("ASSISTANT_DAILY_LIMIT",
        Texts.F("Bạn đã dùng hết {0} câu hỏi hôm nay. Hạn mức sẽ được làm mới vào 0 giờ.", limit), ErrorType.TooManyRequests);

    public static readonly Error Unavailable = new Error("ASSISTANT_UNAVAILABLE",
        "Trợ lý AI tạm thời không trả lời được (dịch vụ Claude lỗi hoặc mất kết nối). Thử lại sau ít phút.", ErrorType.ServiceUnavailable);
}

/// <summary>Một tin của cuộc trò chuyện: <paramref name="Role"/> = user | assistant.</summary>
public sealed record AssistantMessageDto(string Role, string Content);

/// <param name="ToolsUsed">Tên công cụ đã gọi (để giao diện ghi "đã tra: …").</param>
public sealed record AssistantAnswerDto(string Reply, IReadOnlyList<string> ToolsUsed, int UsedToday, int DailyLimit, bool Refused);

public sealed record AssistantStatusDto(bool Enabled, int UsedToday, int DailyLimit, string Model);

/// <summary>Trạng thái trợ lý của người gọi (ẩn/hiện nút chat, số câu còn lại).</summary>
[AllowAuthenticated]
public sealed record GetAssistantStatusQuery : IQuery<AssistantStatusDto>;

/// <summary>Hỏi trợ lý: gửi cả cuộc trò chuyện (chỉ chữ, tin cuối là câu hỏi của người dùng). Máy chủ không lưu nội dung trò chuyện.</summary>
[AllowAuthenticated]
public sealed record AskAssistantCommand(IReadOnlyList<AssistantMessageDto> Messages) : ICommand<AssistantAnswerDto>;

internal sealed class AskAssistantValidator : AbstractValidator<AskAssistantCommand>
{
    public AskAssistantValidator()
    {
        RuleFor(x => x.Messages).NotEmpty()
            .Must(m => m.Count <= AssistantSettings.MaxMessages)
            .WithMessage(_ => Texts.F("Cuộc trò chuyện tối đa {0} tin; hãy bắt đầu cuộc trò chuyện mới.", AssistantSettings.MaxMessages));
        RuleForEach(x => x.Messages).ChildRules(m =>
        {
            m.RuleFor(x => x.Role).Must(r => r is "user" or "assistant").WithMessage(_ => Texts.T("Vai trò tin nhắn không hợp lệ."));
            m.RuleFor(x => x.Content).NotEmpty();
            m.RuleFor(x => x.Content).MaximumLength(AssistantSettings.MaxUserChars).When(x => x.Role == "user");
            m.RuleFor(x => x.Content).MaximumLength(AssistantSettings.MaxAssistantChars).When(x => x.Role == "assistant");
        });
        // Xen kẽ người dùng / trợ lý, bắt đầu và kết thúc bằng người dùng (đúng thứ tự Messages API yêu cầu).
        RuleFor(x => x.Messages).Must(m => m.Count > 0 && m.Select((x, i) => x.Role == (i % 2 == 0 ? "user" : "assistant")).All(ok => ok) && m[^1].Role == "user")
            .When(x => x.Messages is { Count: > 0 })
            .WithMessage(_ => Texts.T("Cuộc trò chuyện phải xen kẽ câu hỏi và câu trả lời, kết thúc bằng câu hỏi."));
    }
}

/// <summary>Một công cụ chỉ đọc cho mô hình. <see cref="InputSchemaJson"/> là JSON Schema của tham số (object).</summary>
public interface IAssistantTool
{
    string Name { get; }
    string Description { get; }
    string InputSchemaJson { get; }

    /// <summary>Chạy công cụ bằng quyền của người hỏi; trả chữ (thường là JSON) cho mô hình. Lỗi do dữ liệu vào → <see cref="AssistantToolException"/>.</summary>
    Task<string> RunAsync(IReadOnlyDictionary<string, JsonElement> input, CancellationToken cancellationToken);
}

/// <summary>Lỗi trả lại cho mô hình dưới dạng tool_result is_error (mô hình tự sửa tham số hoặc báo người dùng).</summary>
public sealed class AssistantToolException(string message) : Exception(message);

/// <summary>Dịch vụ mô hình không trả lời được (lỗi mạng, 5xx, khóa sai…).</summary>
public sealed class AssistantUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

/// <param name="Context">Ghi chú theo lượt (ngày hiện tại, tên người hỏi, ngôn ngữ) – thêm vào câu hỏi cuối, không đưa vào phần system để giữ cache.</param>
public sealed record AssistantModelRequest(string Model, string ApiKey, IReadOnlyList<AssistantMessageDto> Messages, string Context);

public sealed record AssistantModelResult(string Text, IReadOnlyList<string> ToolsUsed, bool Refused, string StopReason, long InputTokens, long OutputTokens,
    int Iterations);

/// <summary>Cổng gọi mô hình (Claude Messages API + vòng tool use) – cài ở Infrastructure; test dùng bản giả.</summary>
public interface IAssistantModel
{
    Task<AssistantModelResult> RunAsync(AssistantModelRequest request, IReadOnlyList<IAssistantTool> tools, CancellationToken cancellationToken);
}

/// <summary>Đếm số câu đã hỏi trong ngày (giờ Việt Nam) từ Audit_Log.</summary>
public interface IAssistantUsageCounter
{
    Task<int> CountSinceAsync(Guid userId, DateTimeOffset sinceUtc, CancellationToken cancellationToken);
}

internal sealed class AssistantHandlers(
    AssistantConfig config,
    IAssistantModel model,
    IAssistantUsageCounter usage,
    IEnumerable<IAssistantTool> tools,
    ICurrentUser currentUser,
    ISecurityModuleApi security,
    IPlatformDbContext db,
    TimeProvider clock,
    ILogger<AssistantHandlers> logger)
    : IQueryHandler<GetAssistantStatusQuery, AssistantStatusDto>, ICommandHandler<AskAssistantCommand, AssistantAnswerDto>
{
    public async Task<Result<AssistantStatusDto>> Handle(GetAssistantStatusQuery query, CancellationToken cancellationToken)
    {
        var allowed = config.Enabled && await IsEmployeeAsync(cancellationToken);
        var used = allowed ? await UsedTodayAsync(cancellationToken) : 0;
        return new AssistantStatusDto(allowed, used, config.DailyLimit, config.Model);
    }

    public async Task<Result<AssistantAnswerDto>> Handle(AskAssistantCommand command, CancellationToken cancellationToken)
    {
        if (!config.Enabled) return AssistantErrors.Disabled;
        if (!await IsEmployeeAsync(cancellationToken)) return AssistantErrors.NotEmployee;
        var limit = config.DailyLimit;
        var used = await UsedTodayAsync(cancellationToken);
        if (used >= limit) return AssistantErrors.LimitReached(limit);

        var me = currentUser.UserId;
        var name = (await security.GetUserSummariesAsync([me], cancellationToken)).FirstOrDefault()?.LoginName ?? currentUser.LoginName ?? "";
        var today = clock.GetLocalToday();
        var context = $"Ngày hiện tại (giờ Việt Nam): {today:dd/MM/yyyy} ({today.DayOfWeek}). Tài khoản người hỏi: {name}. " +
                      $"Ngôn ngữ giao diện: {(LanguageContext.Current == "en" ? "English" : "Tiếng Việt")}.";
        var request = new AssistantModelRequest(config.Model, config.ApiKey!, command.Messages, context);

        AssistantModelResult result;
        try
        {
            // Gọi ngoài TRƯỚC mọi ghi CSDL (SQ00); công cụ chỉ đọc.
            result = await model.RunAsync(request, tools.ToList(), cancellationToken);
        }
        catch (AssistantUnavailableException ex)
        {
            logger.LogWarning(ex, "Trợ lý AI: gọi mô hình lỗi.");
            db.RecordAccess(AssistantSettings.AuditResource, me, AssistantSettings.AuditFailed, new { request.Model, Error = ex.Message });
            await db.SaveChangesAsync(cancellationToken);
            return AssistantErrors.Unavailable;
        }

        // A9: ghi người hỏi, mô hình, công cụ đã gọi, số token – KHÔNG ghi nội dung câu hỏi/câu trả lời.
        db.RecordAccess(AssistantSettings.AuditResource, me, AssistantSettings.AuditAsk, new
        {
            request.Model,
            Tools = result.ToolsUsed,
            result.StopReason,
            result.InputTokens,
            result.OutputTokens,
            result.Iterations,
            Messages = command.Messages.Count,
        });
        await db.SaveChangesAsync(cancellationToken);
        var reply = result.Refused || string.IsNullOrWhiteSpace(result.Text)
            ? Texts.T("Xin lỗi, tôi không trả lời được câu hỏi này. Hãy hỏi cách khác hoặc liên hệ bộ phận phụ trách.")
            : result.Text.Trim();
        return new AssistantAnswerDto(reply, result.ToolsUsed, used + 1, limit, result.Refused);
    }

    /// <summary>"Mọi nhân viên" (chốt 2026-12-10): tài khoản nội bộ loại Employee; tài khoản cổng đối tác và tài khoản kỹ thuật không dùng.</summary>
    private async Task<bool> IsEmployeeAsync(CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated) return false;
        var summary = (await security.GetUserSummariesAsync([currentUser.UserId], cancellationToken)).FirstOrDefault();
        return summary is { Active: true, Type: "Employee" };
    }

    private Task<int> UsedTodayAsync(CancellationToken cancellationToken) =>
        usage.CountSinceAsync(currentUser.UserId, EmsTime.StartOfLocalDayUtc(clock.GetLocalToday()), cancellationToken);
}
