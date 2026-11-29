using Ems.Modules.Security.Infrastructure.Auth;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.UnitTests.Security;

/// <summary>
/// KT-01 (ADR-0006): ngoài Development, máy chủ OIDC phải có issuer công khai (sau nginx API chỉ thấy http://ems-api:8080) và chứng chỉ
/// ký/mã hóa token – thiếu thì API dừng ngay khi khởi động với thông báo chỉ rõ biến cần đặt.
/// </summary>
public sealed class OidcServerSetupTests
{
    private static IConfiguration Config(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(values.Select(v => KeyValuePair.Create(v.Key, (string?)v.Value)))
            {
                ["ConnectionStrings:Ems"] = "Server=(localdb)\\none;Database=x;Trusted_Connection=True",
            })
            .Build();

    [Fact]
    public void Production_without_issuer_fails_at_startup_naming_the_variable()
    {
        var error = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddEmsOidcServer(Config(), isDevelopment: false));
        Assert.Contains("Auth__Oidc__Issuer", error.Message);
    }

    [Fact]
    public void Production_without_token_certificates_fails_at_startup_naming_the_variables()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            new ServiceCollection().AddEmsOidcServer(Config(("Auth:Oidc:Issuer", "https://ems.nah.local/")), isDevelopment: false));
        Assert.Contains("Auth__Oidc__SigningCertificatePath", error.Message);
    }

    [Theory]
    [InlineData(30, 14, 30)] // chốt 2026-11-22: giữ 30 ngày
    [InlineData(5, 14, 15)]  // cấu hình ngắn hơn hạn refresh token → nâng lên để không xóa token còn dùng được
    public void Token_pruning_never_keeps_less_than_the_refresh_token_lifetime(int configured, int refreshDays, int expected)
    {
        var job = new OidcTokenPruningJob(null!, Microsoft.Extensions.Options.Options.Create(new OidcPruningOptions { RetentionDays = configured }),
            Microsoft.Extensions.Options.Options.Create(new OidcOptions { RefreshTokenDays = refreshDays }), TimeProvider.System,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<OidcTokenPruningJob>.Instance);
        Assert.Equal(expected, job.EffectiveRetentionDays);
        Assert.Equal("SEC.OidcTokenPrune", job.Name);
    }

    [Fact]
    public void Worker_registers_the_pruning_job_without_signing_certificates()
    {
        var services = new ServiceCollection().AddLogging().AddEmsOidcTokenPruning(Config());
        Assert.Contains(services, s => s.ImplementationType == typeof(OidcTokenPruningJob));
    }

    [Fact]
    public void Development_infers_the_issuer_and_uses_development_certificates()
    {
        var services = new ServiceCollection().AddEmsOidcServer(Config(), isDevelopment: true);
        Assert.NotEmpty(services);
    }
}
