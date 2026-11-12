using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Ems.BuildingBlocks.Infrastructure;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.IntegrationTests;

/// <summary>
/// GĐ 0: những điều EF InMemory không kiểm được – migration thật, Row_Version do SQL Server sinh, unique index theo công ty, không cascade,
/// script deploy/sql idempotent (chạy hai lần trên CSDL trống).
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class DatabaseTests(EmsApiFixture api)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Bảng của mọi DbContext đã đăng ký (sổ 06 + bảng mở rộng + Audit_Log, Outbox_Event).</summary>
    private HashSet<string> ModelTables()
    {
        using var scope = api.Services.CreateScope();
        var tables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var registration in scope.ServiceProvider.GetServices<DbContextRegistration>())
        {
            var context = (DbContext)scope.ServiceProvider.GetRequiredService(registration.ContextType);
            foreach (var entity in context.Model.GetEntityTypes().Where(e => e.GetTableName() is not null))
                tables.Add($"{entity.GetSchema()}.{entity.GetTableName()}");
        }
        return tables;
    }

    private static async Task<HashSet<string>> DatabaseTablesAsync(string database)
    {
        await using var connection = new SqlConnection(SqlServer.For(database));
        await connection.OpenAsync();
        await using var command = new SqlCommand(
            "SELECT s.name + '.' + t.name FROM sys.tables t JOIN sys.schemas s ON s.schema_id = t.schema_id WHERE t.name NOT LIKE '__EFMigrationsHistory%'",
            connection);
        await using var reader = await command.ExecuteReaderAsync();
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (await reader.ReadAsync()) result.Add(reader.GetString(0));
        return result;
    }

    [IntegrationFact]
    public async Task Host_starts_on_empty_database_applies_every_migration_and_creates_every_model_table()
    {
        Assert.Equal(HttpStatusCode.OK, (await api.Client.GetAsync("/health/ready")).StatusCode);
        using (var scope = api.Services.CreateScope())
            foreach (var registration in scope.ServiceProvider.GetServices<DbContextRegistration>())
            {
                var context = (DbContext)scope.ServiceProvider.GetRequiredService(registration.ContextType);
                Assert.Empty(await context.Database.GetPendingMigrationsAsync());
            }
        var model = ModelTables();
        var database = await DatabaseTablesAsync(api.Database);
        Assert.Empty(model.Except(database));
        Assert.Empty(database.Except(model));
        Assert.True(model.Count >= 105, $"Chỉ có {model.Count} bảng."); // 105 bảng sổ 06 + bảng mở rộng
        // Quy tắc 10: không cascade delete/update.
        Assert.Equal(0, await SqlServer.ScalarAsync<int>(api.Database,
            "SELECT COUNT(*) FROM sys.foreign_keys WHERE delete_referential_action <> 0 OR update_referential_action <> 0"));
    }

    private async Task<(HttpClient Admin, JsonElement Department, string ETag)> DepartmentAsync(string code)
    {
        var admin = await api.ClientAsAsync("admin");
        var created = await admin.PostAsJsonAsync("/api/v1/Department", new { code, name = "Khoa thử", effectiveFrom = "2020-01-01" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return (admin, await created.Content.ReadFromJsonAsync<JsonElement>(Json), created.Headers.ETag!.Tag);
    }

    private static HttpRequestMessage Patch(JsonElement department, string etag, string name)
    {
        var request = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/Department/{department.GetProperty("id").GetGuid()}")
        {
            Content = JsonContent.Create(new { code = department.GetProperty("code").GetString(), name, effectiveFrom = "2020-01-01" }),
        };
        request.Headers.TryAddWithoutValidation("If-Match", etag);
        return request;
    }

    [IntegrationFact]
    public async Task Row_version_generated_by_sql_server_rejects_stale_and_concurrent_updates()
    {
        var (admin, department, etag) = await DepartmentAsync($"RV{Random.Shared.Next(100000):D5}");
        var first = await admin.SendAsync(Patch(department, etag, "Tên mới"));
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.NotEqual(etag, first.Headers.ETag!.Tag); // SQL Server sinh Row_Version mới
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await admin.SendAsync(Patch(department, etag, "Tên cũ"))).StatusCode); // ETag cũ → 412

        // Hai lệnh song song cùng ETag hợp lệ: đúng một lệnh thắng, lệnh kia 412/409 (không mất cập nhật).
        var current = first.Headers.ETag!.Tag;
        var results = await Task.WhenAll(Enumerable.Range(0, 2).Select(i => admin.SendAsync(Patch(department, current, $"Song song {i}"))));
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Single(results, r => r.StatusCode is HttpStatusCode.PreconditionFailed or HttpStatusCode.Conflict);
    }

    [IntegrationFact]
    public async Task Company_unique_index_is_enforced_by_sql_server_under_concurrent_creates()
    {
        var admin = await api.ClientAsAsync("admin");
        var code = $"UQ{Random.Shared.Next(100000):D5}";
        var results = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ =>
            admin.PostAsJsonAsync("/api/v1/Department", new { code, name = "Trùng mã", effectiveFrom = "2020-01-01" })));
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.Created);
        Assert.All(results.Where(r => r.StatusCode != HttpStatusCode.Created), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
    }

    [IntegrationFact]
    public async Task Idempotent_deploy_scripts_build_the_same_schema_and_can_run_twice()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "EMS.sln"))) root = Path.GetDirectoryName(root) ?? throw new InvalidOperationException("Không tìm thấy EMS.sln.");
        var scripts = Directory.GetFiles(Path.Combine(root, "deploy", "sql"), "*.sql").Order(StringComparer.Ordinal).ToList();
        Assert.NotEmpty(scripts);

        var database = SqlServer.NewName("SQL");
        await SqlServer.CreateAsync(database);
        try
        {
            for (var round = 0; round < 2; round++) // AGENTS.md: script --idempotent chạy lại không lỗi
                foreach (var script in scripts)
                    foreach (var batch in Regex.Split(await File.ReadAllTextAsync(script), @"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase)
                                 .Where(b => !string.IsNullOrWhiteSpace(b)))
                        await SqlServer.ExecuteAsync(database, batch);
            var fromScripts = await DatabaseTablesAsync(database);
            var fromHost = await DatabaseTablesAsync(api.Database);
            Assert.Empty(fromHost.Except(fromScripts)); // script deploy đủ mọi bảng mà migration tạo
            Assert.Empty(fromScripts.Except(fromHost));
        }
        finally
        {
            await SqlServer.DropAsync(database);
        }
    }
}
