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

    [Fact]
    public void Development_infers_the_issuer_and_uses_development_certificates()
    {
        var services = new ServiceCollection().AddEmsOidcServer(Config(), isDevelopment: true);
        Assert.NotEmpty(services);
    }
}
