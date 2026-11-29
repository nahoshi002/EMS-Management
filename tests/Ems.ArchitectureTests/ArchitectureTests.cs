using System.Reflection;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using NetArchTest.Rules;

namespace Ems.ArchitectureTests;

/// <summary>
/// Giữ ranh giới Clean Architecture và ranh giới phân hệ (ADR-0001, docs/architecture/overview.md).
/// Ranh giới sạch là điều kiện để sau này tách một phân hệ thành dịch vụ riêng.
/// </summary>
public class ArchitectureTests
{
    private static readonly string[] ModuleNames = ["Organization", "Security", "HumanResource", "Documents", "Platform", "Asset", "Communication", "TimeAttendance", "Payroll", "Purchase", "Finance", "Inventory", "Projects", "Customers", "Cases", "Risks", "Training"];

    private static Assembly Load(string name) => Assembly.Load(name);

    private static Assembly Layer(string module, string layer) => Load($"Ems.Modules.{module}.{layer}");

    public static TheoryData<string> Modules => new(ModuleNames);

    [Fact]
    public void SharedKernel_has_no_dependency_on_other_layers_or_frameworks()
    {
        var result = Types.InAssembly(Load("Ems.SharedKernel")).ShouldNot()
            .HaveDependencyOnAny("Ems.BuildingBlocks", "Ems.Modules", "Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore")
            .GetResult();
        Assert.True(result.IsSuccessful, Describe(result));
    }

    [Theory]
    [MemberData(nameof(Modules))]
    public void Domain_does_not_depend_on_EF_ASPNET_or_outer_layers(string module)
    {
        var result = Types.InAssembly(Layer(module, "Domain")).ShouldNot()
            .HaveDependencyOnAny("Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore", "FluentValidation",
                "Ems.BuildingBlocks", $"Ems.Modules.{module}.Application", $"Ems.Modules.{module}.Infrastructure")
            .GetResult();
        Assert.True(result.IsSuccessful, Describe(result));
    }

    [Theory]
    [MemberData(nameof(Modules))]
    public void Application_does_not_depend_on_infrastructure_or_http(string module)
    {
        var result = Types.InAssembly(Layer(module, "Application")).ShouldNot()
            .HaveDependencyOnAny("Microsoft.AspNetCore", "Microsoft.EntityFrameworkCore.SqlServer", "Microsoft.Data.SqlClient",
                "Ems.BuildingBlocks.Infrastructure", "Ems.BuildingBlocks.Web", $"Ems.Modules.{module}.Infrastructure")
            .GetResult();
        Assert.True(result.IsSuccessful, Describe(result));
    }

    [Theory]
    [MemberData(nameof(Modules))]
    public void Contracts_only_depend_on_shared_kernel(string module)
    {
        var result = Types.InAssembly(Layer(module, "Contracts")).ShouldNot()
            .HaveDependencyOnAny("Ems.BuildingBlocks", "Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore",
                $"Ems.Modules.{module}.Domain", $"Ems.Modules.{module}.Application")
            .GetResult();
        Assert.True(result.IsSuccessful, Describe(result));
    }

    /// <summary>Phân hệ A chỉ được dùng Contracts của phân hệ B (AGENTS.md mục 6, backend-csharp.instructions.md).</summary>
    [Theory]
    [MemberData(nameof(Modules))]
    public void Module_uses_other_modules_only_through_contracts(string module)
    {
        var forbidden = ModuleNames.Where(m => m != module)
            .SelectMany(other => new[] { $"Ems.Modules.{other}.Domain", $"Ems.Modules.{other}.Application", $"Ems.Modules.{other}.Infrastructure" })
            .ToArray();

        foreach (var layer in new[] { "Domain", "Application", "Infrastructure", "Contracts" })
        {
            var result = Types.InAssembly(Layer(module, layer)).ShouldNot().HaveDependencyOnAny(forbidden).GetResult();
            Assert.True(result.IsSuccessful, $"{module}.{layer}: {Describe(result)}");
        }
    }

    /// <summary>BR-IAM-01: mọi use case phải khai báo quyền (hoặc chỉ cần đăng nhập) – không có endpoint "quên" kiểm tra quyền.</summary>
    [Theory]
    [MemberData(nameof(Modules))]
    public void Every_request_declares_permission(string module)
    {
        var undeclared = Layer(module, "Application").GetTypes()
            .Where(t => t is { IsAbstract: false, IsInterface: false }
                        && t.GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IRequest<>)))
            .Where(t => !t.IsDefined(typeof(RequirePermissionAttribute), true) && !t.IsDefined(typeof(AllowAuthenticatedAttribute), true))
            .Select(t => t.FullName)
            .ToList();

        Assert.True(undeclared.Count == 0, "Thiếu [RequirePermission]/[AllowAuthenticated]: " + string.Join(", ", undeclared));
    }

    /// <summary>Handler là chi tiết nội bộ của phân hệ: không public để phân hệ khác không gọi thẳng.</summary>
    [Theory]
    [MemberData(nameof(Modules))]
    public void Handlers_are_internal(string module)
    {
        var publicHandlers = Layer(module, "Application").GetTypes()
            .Where(t => t.IsPublic && t.GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IRequestHandler<,>)))
            .Select(t => t.FullName)
            .ToList();

        Assert.True(publicHandlers.Count == 0, string.Join(", ", publicHandlers));
    }

    /// <summary>
    /// Phân quyền dễ hiểu (chốt 2026-11-14): mọi quyền phân hệ khai báo phải có <see cref="PermissionInfoAttribute"/> (tên + mô tả tiếng Việt) trên hằng mã quyền,
    /// để màn hình vai trò không còn hiện mã trơn.
    /// </summary>
    [Theory]
    [MemberData(nameof(Modules))]
    public void Every_declared_permission_has_a_vietnamese_name_and_description(string module)
    {
        var assembly = Layer(module, "Application");
        var descriptions = PermissionCatalog.Describe(assembly);
        var codes = assembly.GetTypes().Where(t => typeof(IPermissionDefinitionProvider).IsAssignableFrom(t) && !t.IsAbstract)
            .SelectMany(t => ((IPermissionDefinitionProvider)Activator.CreateInstance(t, nonPublic: true)!).GetDefinitions()).Select(d => d.Code).ToList();
        Assert.NotEmpty(codes);
        var missing = codes.Where(c => !descriptions.TryGetValue(c, out var d) || string.IsNullOrWhiteSpace(d.Name) || string.IsNullOrWhiteSpace(d.Description)).ToList();
        Assert.True(missing.Count == 0, "Thiếu [PermissionInfo]: " + string.Join(", ", missing));
    }

    private static string Describe(TestResult result) =>
        result.IsSuccessful ? string.Empty : "Vi phạm: " + string.Join(", ", result.FailingTypeNames ?? []);
}
