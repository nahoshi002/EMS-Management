using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Data.SqlClient;

namespace Ems.IntegrationTests;

/// <summary>Bật test khi có SQL Server (biến môi trường EMS_INTEGRATION_SQL); thiếu thì bỏ qua – kiểm thử đơn vị vẫn chạy bình thường.</summary>
public sealed class IntegrationFactAttribute : FactAttribute
{
    public IntegrationFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(SqlServer.ServerConnection))
            Skip = $"Đặt {SqlServer.VariableName} (chuỗi kết nối SQL Server, không cần Database) để chạy kiểm thử tích hợp.";
    }
}

public static class SqlServer
{
    public const string VariableName = "EMS_INTEGRATION_SQL";

    public static string? ServerConnection => Environment.GetEnvironmentVariable(VariableName);

    /// <summary>Chuỗi kết nối tới CSDL riêng (tên ngẫu nhiên) trên máy chủ kiểm thử.</summary>
    public static string For(string database) =>
        new SqlConnectionStringBuilder(ServerConnection) { InitialCatalog = database, MultipleActiveResultSets = false }.ConnectionString;

    public static async Task ExecuteAsync(string database, string sql)
    {
        await using var connection = new SqlConnection(For(database));
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection) { CommandTimeout = 300 };
        await command.ExecuteNonQueryAsync();
    }

    public static async Task<T> ScalarAsync<T>(string database, string sql)
    {
        await using var connection = new SqlConnection(For(database));
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        return (T)Convert.ChangeType((await command.ExecuteScalarAsync())!, typeof(T));
    }

    public static async Task CreateAsync(string database) => await ExecuteAsync("master", $"CREATE DATABASE [{database}]");

    public static async Task DropAsync(string database)
    {
        SqlConnection.ClearAllPools();
        await ExecuteAsync("master",
            $"IF DB_ID(N'{database}') IS NOT NULL BEGIN ALTER DATABASE [{database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{database}]; END");
    }

    public static string NewName(string prefix) => $"EMS_IT_{prefix}_{Guid.NewGuid():N}"[..40];
}

/// <summary>
/// Host API thật (Program) trên CSDL trống riêng: migration lúc khởi động + bootstrap công ty NAH, tài khoản admin (cấu hình Development).
/// </summary>
public sealed class EmsApiFixture : IAsyncLifetime
{
    private WebApplicationFactory<Program>? _factory;
    private readonly string _fileRoot = Path.Combine(Path.GetTempPath(), "ems-it", Guid.NewGuid().ToString("N"));

    public string Database { get; } = SqlServer.NewName("API");

    public HttpClient Client { get; private set; } = null!;

    public IServiceProvider Services => _factory!.Services;

    public async Task InitializeAsync()
    {
        if (string.IsNullOrWhiteSpace(SqlServer.ServerConnection)) return;
        await SqlServer.CreateAsync(Database);
        var signingKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:Ems", SqlServer.For(Database));
            builder.UseSetting("Auth:Jwt:SigningKey", signingKey);
            builder.UseSetting("Database:ApplyMigrationsOnStartup", "true");
            builder.UseSetting("FileStore:RootPath", _fileRoot);
            // Chấm công khuôn mặt (2026-12-06): ảnh giả thay ảnh người thật – xem FakeFaceAnalyzer.
            builder.ConfigureTestServices(services =>
                services.AddSingleton<Ems.Modules.TimeAttendance.Application.MobilePunches.IFaceAnalyzer, FakeFaceAnalyzer>());
        });
        Client = _factory.CreateClient();
    }

    /// <summary>Token Dev của tài khoản đăng nhập (công ty NAH do bootstrap tạo).</summary>
    public async Task<HttpClient> ClientAsAsync(string login)
    {
        var response = await Client.PostAsJsonAsync("/api/v1/Auth/Dev-Token", new { companyCode = "NAH", loginName = login });
        response.EnsureSuccessStatusCode();
        var token = (await response.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken;
        var client = _factory!.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    /// <summary>Client giống trình duyệt cho luồng đăng nhập OIDC (KT-01): giữ cookie, KHÔNG tự theo chuyển hướng để kiểm từng bước.</summary>
    public HttpClient CreateBrowser() =>
        _factory!.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });

    public async Task DisposeAsync()
    {
        Client?.Dispose();
        if (_factory is not null) await _factory.DisposeAsync();
        if (!string.IsNullOrWhiteSpace(SqlServer.ServerConnection)) await SqlServer.DropAsync(Database);
        if (Directory.Exists(_fileRoot))
        {
            foreach (var file in Directory.EnumerateFiles(_fileRoot, "*", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.Normal);
            Directory.Delete(_fileRoot, true);
        }
    }

    private sealed record TokenResponse(string AccessToken);
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<EmsApiFixture>
{
    public const string Name = "EMS API trên SQL Server";
}
