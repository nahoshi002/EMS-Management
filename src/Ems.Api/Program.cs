using Ems.Api.Auth;
using Ems.Api.Startup;
using Ems.BuildingBlocks.Application;
using Ems.BuildingBlocks.Infrastructure;
using Ems.BuildingBlocks.Infrastructure.Settings;
using Ems.BuildingBlocks.Infrastructure.Persistence;
using Ems.BuildingBlocks.Web;
using Ems.BuildingBlocks.Web.Modules;
using Ems.Modules.Asset.Infrastructure;
using Ems.Modules.Communication.Infrastructure;
using Ems.Modules.TimeAttendance.Infrastructure;
using Ems.Modules.Documents.Infrastructure;
using Ems.Modules.HumanResource.Infrastructure;
using Ems.Modules.Organization.Infrastructure;
using Ems.Modules.Platform.Infrastructure;
using Ems.Modules.Security.Infrastructure;
using Ems.Modules.Security.Infrastructure.Auth;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);
// Module cấu hình (2026-11-23): tham số sửa trên màn hình (bảng Platform.System_Setting) – sau biến môi trường nên được ưu tiên, tự nạp lại.
builder.Configuration.AddEmsDatabaseSettings();

// Danh sách phân hệ được nạp vào host này. Tách dịch vụ = tạo host mới chỉ nạp module tương ứng.
IModule[] modules = Ems.Hosting.EmsModules.All(); // src/Shared/EmsModules.cs – một danh sách cho API và Worker

builder.Services.AddEmsWebCore();                                   // phải trước Infrastructure (ICurrentUser từ claim)
builder.Services.AddEmsApplicationCore();
builder.Services.AddEmsInfrastructureCore(builder.Configuration);
builder.Services.AddModules(builder.Configuration, modules);
builder.Services.AddEmsAuthentication(builder.Configuration, builder.Environment.IsDevelopment()); // KT-01: máy chủ OIDC + kiểm token
builder.Services.AddEmsOpenApi();
builder.Services.AddHealthChecks().AddDbContextCheck<SharedDbContext>("sql", tags: ["ready"]);
builder.Services.AddScoped<SystemBootstrapper>();
builder.Services.AddEmsRateLimiting(builder.Configuration); // chốt bảo mật 2026-12-06: giới hạn tần suất địa chỉ không cần đăng nhập
// Nén phản hồi JSON của API (tối ưu 2026-11-29): cấu hình triển khai hiện chưa bật gzip ở nginx. Chỉ áp cho /api (không áp cho /connect, /account).
builder.Services.AddResponseCompression(o =>
{
    o.EnableForHttps = true;
    o.Providers.Add<Microsoft.AspNetCore.ResponseCompression.BrotliCompressionProvider>();
    o.Providers.Add<Microsoft.AspNetCore.ResponseCompression.GzipCompressionProvider>();
    o.MimeTypes = Microsoft.AspNetCore.ResponseCompression.ResponseCompressionDefaults.MimeTypes.Concat(["application/problem+json"]);
});
builder.Services.Configure<Microsoft.AspNetCore.ResponseCompression.BrotliCompressionProviderOptions>(o => o.Level = System.IO.Compression.CompressionLevel.Fastest);
builder.Services.Configure<Microsoft.AspNetCore.ResponseCompression.GzipCompressionProviderOptions>(o => o.Level = System.IO.Compression.CompressionLevel.Fastest);

// CORS chỉ khi cấu hình Cors:AllowedOrigins (Development: bản xem thử app trên web, Expo cổng 8081). Production để trống: web chạy cùng
// origin qua nginx, app native không bị CORS.
var corsOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
if (corsOrigins.Length > 0)
    builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins(corsOrigins).AllowAnyHeader().AllowAnyMethod()
        .WithExposedHeaders("ETag", "Content-Disposition")));

var app = builder.Build();

app.UseEmsWebCore();
app.UseRateLimiter();
app.UseWhen(ctx => ctx.Request.Path.StartsWithSegments("/api"), branch => branch.UseResponseCompression());
if (corsOrigins.Length > 0) app.UseCors();
app.UseAuthentication();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
    app.MapScalarApiReference().AllowAnonymous();   // http://localhost:5080/scalar
    app.MapDevTokenEndpoint();
}

app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains("ready") }).AllowAnonymous();
app.MapModules();
app.MapAccountEndpoints();   // KT-01: /account/login, /account/change-password
app.MapOidcEndpoints();      // KT-01: /connect/authorize, /connect/token, /connect/endsession

await app.RunStartupTasksAsync();
await app.RunAsync();

public partial class Program;
