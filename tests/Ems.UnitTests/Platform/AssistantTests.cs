using System.Net;
using System.Text;
using System.Text.Json;
using Anthropic;
using Ems.BuildingBlocks.Application.Dashboard;
using Ems.Modules.Platform.Application;
using Ems.Modules.Platform.Application.Assistant;
using Ems.Modules.Platform.Application.Settings;
using Ems.Modules.Platform.Infrastructure.Assistant;
using Ems.Modules.Security.Domain;
using Ems.Modules.Security.Domain.Users;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Ems.UnitTests.Platform;

/// <summary>
/// Trợ lý AI (chốt 2026-12-10): Claude Messages API + công cụ chỉ đọc chạy bằng quyền người hỏi; mọi nhân viên; hạn mức/ngày; ghi Audit_Log không lưu nội dung.
/// Ca A1–A10 trong danh sách đã duyệt.
/// </summary>
public sealed class AssistantTests : IDisposable
{
    private readonly FakeAssistantModel _model = new();
    private readonly TestApp _app;

    public AssistantTests() => _app = new TestApp(configure: s =>
    {
        s.AddSingleton<IAssistantModel>(_model);
        s.AddScoped<IAssistantUsageCounter, AuditAssistantUsageCounter>();
        s.AddSingleton<IUserGuideIndex>(new FileUserGuideIndex(GuideFixture.Directory));
        s.AddScoped<IDashboardContributor, FakeContributor>(_ => new FakeContributor("CER", [Widget("CER.Credential_Expiring", 2)]));
        s.AddScoped<IDashboardContributor, FakeContributor>(_ => new FakeContributor("PAY", [Widget("PAY.Latest_Gross", 999_000_000)]));
        s.AddScoped<IDashboardContributor, FakeContributor>(_ => new FakeContributor("HR", [Widget("PAY.Leaked_Total", 1), Widget("HR.Probation_Ending", 1)]));
    });

    public void Dispose() => _app.Dispose();

    private static DashboardWidgetDto Widget(string key, decimal value) => new(key, "Me", value, DashboardSeverity.Warning, "/x");

    private async Task EnableAsync(int limit = 50)
    {
        _app.Settings.Values[AssistantSettings.Enabled] = "true";
        _app.Settings.Values[AssistantSettings.ApiKey] = "sk-test";
        _app.Settings.Values[AssistantSettings.DailyLimit] = limit.ToString();
        await LoginAsAsync(UserType.Employee);
    }

    private Task LoginAsAsync(UserType type) => _app.Sec(async db =>
    {
        var user = User.Create(_app.User.CompanyId, "nv-" + Guid.NewGuid().ToString("N")[..6], type, type == UserType.Employee ? Guid.NewGuid() : null, null);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        _app.User.UserId = user.Id;
        return 0;
    });

    private static AskAssistantCommand Ask(string question) => new([new("user", question)]);

    [Fact]
    public async Task A2_A10_switched_off_or_missing_key_refuses_without_calling_the_model()
    {
        await LoginAsAsync(UserType.Employee);
        Assert.Equal("ASSISTANT_DISABLED", (await _app.Send(Ask("Xin chào"))).Error.Code);
        Assert.False((await _app.Send(new GetAssistantStatusQuery())).Value.Enabled);

        _app.Settings.Values[AssistantSettings.Enabled] = "true"; // bật nhưng chưa có khóa API
        Assert.Equal("ASSISTANT_DISABLED", (await _app.Send(Ask("Xin chào"))).Error.Code);
        Assert.Equal(0, _model.Calls.Count);
    }

    [Theory]
    [InlineData(UserType.Service)]
    [InlineData(UserType.Partner)]
    public async Task A1_only_employee_accounts_may_use_the_assistant(UserType type)
    {
        await EnableAsync();
        await LoginAsAsync(type);
        var result = await _app.Send(Ask("Xin chào"));
        Assert.Equal(ErrorType.Forbidden, result.Error.Type);
        Assert.Equal("ASSISTANT_EMPLOYEES_ONLY", result.Error.Code);
        Assert.False((await _app.Send(new GetAssistantStatusQuery())).Value.Enabled);
        Assert.Equal(0, _model.Calls.Count);
    }

    [Fact]
    public async Task A9_answer_is_returned_and_audited_without_conversation_content()
    {
        await EnableAsync();
        _model.Next = new AssistantModelResult("Bạn vào /approvals để duyệt.", ["list_my_pending_approvals"], false, "end_turn", 1200, 80, 2);

        var answer = await _app.Send(Ask("Tôi có hồ sơ bí-mật-XYZ nào chờ duyệt?"));

        Assert.True(answer.IsSuccess);
        Assert.Equal("Bạn vào /approvals để duyệt.", answer.Value.Reply);
        Assert.Equal(["list_my_pending_approvals"], answer.Value.ToolsUsed);
        Assert.Equal(1, answer.Value.UsedToday);
        var call = Assert.Single(_model.Calls);
        Assert.Equal("claude-opus-5-5", call.Request.Model); // mặc định chốt 2026-12-10
        Assert.Equal("sk-test", call.Request.ApiKey);
        Assert.Contains("10/11/2026", call.Request.Context); // ngày theo giờ Việt Nam
        Assert.Equal(["search_user_guide", "get_my_overview", "list_my_pending_approvals"], call.ToolNames);

        var audit = await _app.Sys(db => db.AuditLogs.SingleAsync(a => a.Action == AssistantSettings.AuditAsk));
        Assert.Equal(_app.User.UserId, audit.ResourceId);
        Assert.Contains("list_my_pending_approvals", audit.BeforeAfter);
        Assert.Contains("1200", audit.BeforeAfter);
        Assert.DoesNotContain("XYZ", audit.BeforeAfter); // không lưu nội dung câu hỏi
        Assert.DoesNotContain("approvals để duyệt", audit.BeforeAfter);
        Assert.Equal(1, (await _app.Send(new GetAssistantStatusQuery())).Value.UsedToday);
    }

    [Fact]
    public async Task A7_daily_limit_returns_429_and_resets_next_local_day()
    {
        await EnableAsync(limit: 2);
        Assert.True((await _app.Send(Ask("1"))).IsSuccess);
        Assert.True((await _app.Send(Ask("2"))).IsSuccess);

        var third = await _app.Send(Ask("3"));
        Assert.Equal(ErrorType.TooManyRequests, third.Error.Type);
        Assert.Equal("ASSISTANT_DAILY_LIMIT", third.Error.Code);
        Assert.Equal(2, _model.Calls.Count);

        // 0 giờ hôm sau theo giờ Việt Nam (UTC+7) = 17:00 UTC hôm nay.
        _app.Clock.Now = new DateTimeOffset(2026, 11, 10, 17, 0, 0, TimeSpan.Zero);
        Assert.True((await _app.Send(Ask("4"))).IsSuccess);
    }

    [Fact]
    public async Task A8_model_failure_returns_503_logs_failure_and_does_not_use_quota()
    {
        await EnableAsync(limit: 1);
        _model.Throw = new AssistantUnavailableException("Claude API: Anthropic5xxException");

        var failed = await _app.Send(Ask("Xin chào"));
        Assert.Equal(ErrorType.ServiceUnavailable, failed.Error.Type);
        Assert.Equal("ASSISTANT_UNAVAILABLE", failed.Error.Code);
        Assert.Equal(1, await _app.Sys(db => db.AuditLogs.CountAsync(a => a.Action == AssistantSettings.AuditFailed)));

        _model.Throw = null;
        Assert.True((await _app.Send(Ask("Xin chào lần nữa"))).IsSuccess); // lượt lỗi không tính vào hạn mức
    }

    [Fact]
    public async Task Refusal_gives_a_polite_reply()
    {
        await EnableAsync();
        _model.Next = new AssistantModelResult("", [], true, "refusal", 10, 0, 1);
        var answer = await _app.Send(Ask("..."));
        Assert.True(answer.Value.Refused);
        Assert.StartsWith("Xin lỗi", answer.Value.Reply);
    }

    [Fact]
    public async Task Conversation_must_alternate_end_with_user_and_respect_size_limits()
    {
        await EnableAsync();
        Assert.Equal(ErrorType.Validation, (await _app.Send(new AskAssistantCommand([]))).Error.Type);
        Assert.Equal(ErrorType.Validation, (await _app.Send(new AskAssistantCommand([new("user", "a"), new("assistant", "b")]))).Error.Type);
        Assert.Equal(ErrorType.Validation, (await _app.Send(new AskAssistantCommand([new("user", "a"), new("user", "b")]))).Error.Type);
        Assert.Equal(ErrorType.Validation, (await _app.Send(new AskAssistantCommand([new("system", "a")]))).Error.Type);
        Assert.Equal(ErrorType.Validation, (await _app.Send(Ask(new string('x', AssistantSettings.MaxUserChars + 1)))).Error.Type);
        var tooMany = Enumerable.Range(0, AssistantSettings.MaxMessages + 1).Select(i => new AssistantMessageDto(i % 2 == 0 ? "user" : "assistant", "x")).ToList();
        Assert.Equal(ErrorType.Validation, (await _app.Send(new AskAssistantCommand(tooMany))).Error.Type);
        Assert.Empty(_model.Calls);

        Assert.True((await _app.Send(new AskAssistantCommand([new("user", "a"), new("assistant", "b"), new("user", "c")]))).IsSuccess);
    }

    [Fact]
    public async Task A5_A6_tools_are_read_only_and_overview_never_contains_salary_figures()
    {
        await EnableAsync();
        await using var scope = _app.CreateScope();
        var tools = scope.ServiceProvider.GetServices<IAssistantTool>().ToList();
        // A6: chỉ có 3 công cụ đọc – không có công cụ tạo/sửa/duyệt nào để một câu lệnh chèn trong dữ liệu có thể lợi dụng.
        Assert.Equal(["search_user_guide", "get_my_overview", "list_my_pending_approvals"], tools.Select(t => t.Name));

        var overview = await tools.Single(t => t.Name == "get_my_overview").RunAsync(new Dictionary<string, JsonElement>(), default);
        Assert.Contains("CER.Credential_Expiring", overview);
        Assert.Contains("HR.Probation_Ending", overview);
        Assert.DoesNotContain("PAY.", overview); // A5: bỏ cả phân hệ PAY lẫn ô PAY.* do phân hệ khác trả
        Assert.DoesNotContain("999000000", overview);
    }

    [Fact]
    public async Task A3_A4_pending_approvals_tool_runs_with_the_askers_own_permission()
    {
        await EnableAsync();
        await using var scope = _app.CreateScope();
        var tool = scope.ServiceProvider.GetServices<IAssistantTool>().Single(t => t.Name == "list_my_pending_approvals");

        _app.Permissions.AllowAll = false; // người hỏi không có quyền duyệt → công cụ trả "không có quyền", không lộ dữ liệu
        var denied = await tool.RunAsync(new Dictionary<string, JsonElement>(), default);
        Assert.Contains("\"allowed\":false", denied);
        Assert.Contains(_app.Denied.Records, r => r.Permission == PlatformPermissions.Task.Decide);

        _app.Permissions.Granted.Add(PlatformPermissions.Task.Decide);
        var allowed = await tool.RunAsync(new Dictionary<string, JsonElement>(), default);
        Assert.Contains("\"allowed\":true", allowed);
        Assert.Contains("\"count\":0", allowed);
    }

    [Fact]
    public void Guide_search_ignores_diacritics_drops_images_and_ranks_headings_first()
    {
        var index = new FileUserGuideIndex(GuideFixture.Directory);
        var hits = index.Search("cham cong khuon mat", 3);
        Assert.NotEmpty(hits);
        Assert.Equal("Chấm công khuôn mặt", hits[0].Heading);
        Assert.Equal("04-cham-cong – Chấm công", hits[0].Chapter);
        Assert.DoesNotContain("![", hits[0].Text);
        Assert.Empty(index.Search("và của", 3)); // chỉ từ dừng
        Assert.Empty(new FileUserGuideIndex(Path.Combine(GuideFixture.Directory, "khong-co")).Search("cham cong", 3));
    }

    [Fact]
    public void Real_user_guide_is_indexed_and_answers_account_questions_from_chapter_02()
    {
        var root = Path.Combine(FindRepoRoot(), "docs", "guides");
        var hits = new FileUserGuideIndex(root).Search("tạo tài khoản mật khẩu tạm", 3);
        Assert.NotEmpty(hits);
        Assert.StartsWith("02-", hits[0].Chapter);
    }

    [Fact]
    public void Api_key_is_a_secret_setting_requiring_the_integration_permission()
    {
        var key = SettingCatalog.Find(AssistantSettings.ApiKey)!;
        Assert.Equal(SettingKind.Secret, key.Kind);
        Assert.Equal("false", SettingCatalog.Find(AssistantSettings.Enabled)!.Default);
        Assert.Equal("50", SettingCatalog.Find(AssistantSettings.DailyLimit)!.Default);
        Assert.Equal("claude-opus-5-5", SettingCatalog.Find(AssistantSettings.Model)!.Default);
    }

    /// <summary>
    /// Vòng tool use với Claude API giả (HTTP): lượt 1 mô hình gọi công cụ → EMS chạy công cụ, gửi lại nguyên khối trả về (kể cả thinking có chữ ký) và
    /// tool_result; lượt 2 trả lời. Kiểm cả fallback khi từ chối và bật fallback phía máy chủ.
    /// </summary>
    [Fact]
    public async Task Claude_loop_runs_tools_echoes_blocks_and_returns_the_final_text()
    {
        var http = new ScriptedHandler(
            """
            {"id":"msg_1","type":"message","role":"assistant","model":"claude-opus-5-5","stop_reason":"tool_use","stop_sequence":null,
             "content":[{"type":"thinking","thinking":"","signature":"sig-1"},
                        {"type":"tool_use","id":"toolu_1","name":"search_user_guide","input":{"query":"nghỉ phép"}},
                        {"type":"tool_use","id":"toolu_2","name":"xoa_du_lieu","input":{}}],
             "usage":{"input_tokens":100,"output_tokens":20}}
            """,
            """
            {"id":"msg_2","type":"message","role":"assistant","model":"claude-opus-5-5","stop_reason":"end_turn","stop_sequence":null,
             "content":[{"type":"text","text":"Bạn tạo đơn nghỉ ở /time/leaves."}],
             "usage":{"input_tokens":300,"output_tokens":30}}
            """);
        var model = new ClaudeAssistantModel(NullLogger<ClaudeAssistantModel>.Instance,
            key => new AnthropicClient { ApiKey = key, HttpClient = new HttpClient(http), MaxRetries = 0 });
        var guide = new SearchUserGuideTool(new FileUserGuideIndex(GuideFixture.Directory));

        var result = await model.RunAsync(new AssistantModelRequest("claude-opus-5-5", "sk-test", [new("user", "Xin nghỉ phép thế nào?")], "Ngày 10/11/2026"),
            [guide], default);

        Assert.Equal("Bạn tạo đơn nghỉ ở /time/leaves.", result.Text);
        Assert.Equal(["search_user_guide", "xoa_du_lieu"], result.ToolsUsed);
        Assert.Equal(400, result.InputTokens);
        Assert.Equal(2, result.Iterations);
        Assert.Equal(2, http.Bodies.Count);

        using var first = JsonDocument.Parse(http.Bodies[0]);
        Assert.Equal("claude-opus-5-5", first.RootElement.GetProperty("model").GetString());
        Assert.Equal("adaptive", first.RootElement.GetProperty("thinking").GetProperty("type").GetString());
        Assert.Equal("default", first.RootElement.GetProperty("fallbacks").GetString());
        Assert.Contains("[Ngữ cảnh: Ngày 10/11/2026]", http.Bodies[0]);
        Assert.Contains("server-side-fallback-2026-07-01", http.BetaHeaders[0]);

        using var second = JsonDocument.Parse(http.Bodies[1]);
        var messages = second.RootElement.GetProperty("messages");
        Assert.Equal(3, messages.GetArrayLength());
        var echoed = messages[1].GetProperty("content");
        Assert.Equal("sig-1", echoed[0].GetProperty("signature").GetString()); // thinking gửi lại nguyên vẹn
        var results = messages[2].GetProperty("content");
        Assert.Equal(2, results.GetArrayLength()); // mọi tool_result trong MỘT tin
        Assert.Equal("toolu_1", results[0].GetProperty("tool_use_id").GetString());
        Assert.Contains("Chấm công", results[0].GetProperty("content").ToString());
        Assert.True(results[1].GetProperty("is_error").GetBoolean()); // công cụ lạ (không có công cụ ghi) → lỗi, không chạy gì
    }

    [Fact]
    public async Task Claude_refusal_and_http_errors_are_mapped()
    {
        var refusal = new ScriptedHandler(
            """
            {"id":"msg_1","type":"message","role":"assistant","model":"claude-opus-5-5","stop_reason":"refusal","stop_sequence":null,"content":[],
             "stop_details":{"type":"refusal","category":null,"explanation":null},"usage":{"input_tokens":5,"output_tokens":0}}
            """);
        var model = new ClaudeAssistantModel(NullLogger<ClaudeAssistantModel>.Instance,
            key => new AnthropicClient { ApiKey = key, HttpClient = new HttpClient(refusal), MaxRetries = 0 });
        var refused = await model.RunAsync(new AssistantModelRequest("claude-opus-5-5", "k", [new("user", "x")], "c"), [], default);
        Assert.True(refused.Refused);

        var failing = new ScriptedHandler { Status = HttpStatusCode.InternalServerError };
        var broken = new ClaudeAssistantModel(NullLogger<ClaudeAssistantModel>.Instance,
            key => new AnthropicClient { ApiKey = key, HttpClient = new HttpClient(failing), MaxRetries = 0 });
        await Assert.ThrowsAsync<AssistantUnavailableException>(() =>
            broken.RunAsync(new AssistantModelRequest("claude-opus-5-5", "k", [new("user", "x")], "c"), [], default));
    }

    private static string FindRepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "EMS.sln"))) return dir.FullName;
        throw new InvalidOperationException("Không tìm thấy EMS.sln.");
    }

    private sealed class FakeContributor(string module, IReadOnlyList<DashboardWidgetDto> widgets) : IDashboardContributor
    {
        public string Module => module;
        public Task<IReadOnlyList<DashboardWidgetDto>> GetWidgetsAsync(CancellationToken cancellationToken) => Task.FromResult(widgets);
    }

    private sealed class FakeAssistantModel : IAssistantModel
    {
        public List<(AssistantModelRequest Request, IReadOnlyList<string> ToolNames)> Calls { get; } = [];
        public AssistantModelResult Next { get; set; } = new("Xin chào!", [], false, "end_turn", 10, 5, 1);
        public Exception? Throw { get; set; }

        public Task<AssistantModelResult> RunAsync(AssistantModelRequest request, IReadOnlyList<IAssistantTool> tools, CancellationToken cancellationToken)
        {
            if (Throw is not null) throw Throw;
            Calls.Add((request, tools.Select(t => t.Name).ToList()));
            return Task.FromResult(Next);
        }
    }

    private sealed class ScriptedHandler(params string[] responses) : HttpMessageHandler
    {
        private int _next;
        public HttpStatusCode Status { get; init; } = HttpStatusCode.OK;
        public List<string> Bodies { get; } = [];
        public List<string> BetaHeaders { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Bodies.Add(request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken));
            BetaHeaders.Add(request.Headers.TryGetValues("anthropic-beta", out var v) ? string.Join(",", v) : "");
            var body = Status == HttpStatusCode.OK ? responses[Math.Min(_next++, responses.Length - 1)]
                : """{"type":"error","error":{"type":"api_error","message":"boom"}}""";
            return new HttpResponseMessage(Status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    /// <summary>Hai chương hướng dẫn mẫu trong thư mục tạm.</summary>
    private static class GuideFixture
    {
        public static readonly string Directory = Create();

        private static string Create()
        {
            var dir = Path.Combine(Path.GetTempPath(), "ems-guides-" + Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "04-cham-cong.md"), """
                # Chấm công

                ## Đơn nghỉ phép

                Vào Chấm công → Đơn nghỉ, bấm Thêm mới, chọn loại nghỉ và khoảng ngày rồi Trình duyệt. Trưởng khoa duyệt đơn.

                ## Chấm công khuôn mặt

                ![ảnh màn hình](images/face.png)
                Mở app, bấm Chấm công: app mở camera trước, chụp ảnh nhìn thẳng rồi ảnh quay đầu theo hướng dẫn. Khuôn mặt không khớp thì lượt chờ duyệt.
                """);
            File.WriteAllText(Path.Combine(dir, "11-van-ban.md"), """
                # Văn bản

                ## Số văn bản

                Số văn bản tự động cấp khi phát hành theo mẫu của loại văn bản, chấm công không liên quan.
                """);
            return dir;
        }
    }
}
