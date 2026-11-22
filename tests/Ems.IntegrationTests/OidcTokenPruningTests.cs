using Ems.Modules.Security.Infrastructure.Auth;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Ems.IntegrationTests;

/// <summary>
/// ADR-0006 (chốt 2026-11-22): Worker dọn Security.OIDC_Token – chỉ xóa dòng tạo trước 30 ngày VÀ đã hết hạn/thu hồi; token còn hiệu lực
/// hoặc mới hơn 30 ngày được giữ. Chạy trên SQL Server thật (EF Core store của OpenIddict).
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class OidcTokenPruningTests(EmsApiFixture api)
{
    [Fact]
    public async Task Prunes_only_tokens_older_than_retention_that_are_no_longer_valid()
    {
        var subject = $"prune-{Guid.NewGuid():N}";
        var now = DateTimeOffset.UtcNow;
        string created;
        using (var scope = api.Services.CreateScope())
        {
            var tokens = scope.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>();
            async Task<string> Create(int createdDaysAgo, int expiresInDays, string status)
            {
                var token = await tokens.CreateAsync(new OpenIddictTokenDescriptor
                {
                    Subject = subject, Type = TokenTypeHints.RefreshToken, Status = status,
                    CreationDate = now.AddDays(-createdDaysAgo), ExpirationDate = now.AddDays(expiresInDays),
                });
                return (await tokens.GetIdAsync(token))!;
            }
            created = string.Join(",",
                await Create(40, -26, Statuses.Valid),    // hết hạn từ lâu → xóa
                await Create(40, 5, Statuses.Revoked),    // đã thu hồi, tạo trước 30 ngày → xóa
                await Create(20, -6, Statuses.Valid),     // hết hạn nhưng mới 20 ngày → giữ
                await Create(40, 10, Statuses.Valid));    // còn hiệu lực → giữ
        }
        var ids = created.Split(',');

        var job = new OidcTokenPruningJob(
            api.Services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new OidcPruningOptions { RetentionDays = 30 }),
            Options.Create(new OidcOptions { RefreshTokenDays = 14 }),
            TimeProvider.System,
            NullLogger<OidcTokenPruningJob>.Instance);
        await job.RunAsync(CancellationToken.None);

        using var check = api.Services.CreateScope();
        var manager = check.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>();
        var left = new List<string>();
        await foreach (var token in manager.FindBySubjectAsync(subject)) left.Add((await manager.GetIdAsync(token))!);
        Assert.Equal(new[] { ids[2], ids[3] }.Order(), left.Order());
    }
}
