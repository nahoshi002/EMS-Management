using Ems.BuildingBlocks.Infrastructure.Persistence;
using Ems.BuildingBlocks.Infrastructure.Security;
using Ems.Modules.Documents.Infrastructure.Persistence;
using Ems.Modules.HumanResource.Infrastructure.Persistence;
using Ems.Modules.Organization.Infrastructure.Persistence;
using Ems.Modules.Platform.Infrastructure.Persistence;
using Ems.Modules.Security.Infrastructure.Persistence;
using Ems.Tools.ModelGen.Model;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Ems.UnitTests.ModelGen;

/// <summary>
/// Đối chiếu mô hình EF (cả phần viết tay ORG/IAM lẫn phần sinh HR) với sổ 06: đủ cột, đúng tên, kiểu, độ dài, bắt buộc.
/// Lệch sổ 06 thì test đỏ – sửa mã, không sửa test (AGENTS.md quy tắc 13, 16).
/// </summary>
public class ModelConformanceTests
{
    private const string FakeConnection = "Server=localhost;Database=EMS_ModelOnly;Trusted_Connection=True;TrustServerCertificate=True";
    private static readonly EmsDbContextServices Services = new(new AnonymousCurrentUser(), TimeProvider.System, new FixedCorrelation());

    public static TheoryData<string> Contexts => new(["Shared", "Organization", "Security", "HumanResource", "Documents", "Platform", "Asset", "Communication", "TimeAttendance", "Payroll", "Purchase", "Finance", "Inventory", "Projects", "Customers", "Cases", "Risks", "Training"]);

    private static DbContext Create(string name) => name switch
    {
        "Shared" => new SharedDbContext(Options<SharedDbContext>(), Services),
        "Organization" => new OrganizationDbContext(Options<OrganizationDbContext>(), Services),
        "Security" => new SecurityDbContext(Options<SecurityDbContext>(), Services),
        "HumanResource" => new HumanResourceDbContext(Options<HumanResourceDbContext>(), Services),
        "Documents" => new DocumentsDbContext(Options<DocumentsDbContext>(), Services),
        "Platform" => new PlatformDbContext(Options<PlatformDbContext>(), Services),
        "Asset" => new Ems.Modules.Asset.Infrastructure.Persistence.AssetDbContext(
            Options<Ems.Modules.Asset.Infrastructure.Persistence.AssetDbContext>(), Services),
        "Communication" => new Ems.Modules.Communication.Infrastructure.Persistence.CommunicationDbContext(
            Options<Ems.Modules.Communication.Infrastructure.Persistence.CommunicationDbContext>(), Services),
        "TimeAttendance" => new Ems.Modules.TimeAttendance.Infrastructure.Persistence.TimeDbContext(
            Options<Ems.Modules.TimeAttendance.Infrastructure.Persistence.TimeDbContext>(), Services),
        "Payroll" => new Ems.Modules.Payroll.Infrastructure.Persistence.PayrollDbContext(
            Options<Ems.Modules.Payroll.Infrastructure.Persistence.PayrollDbContext>(), Services),
        "Purchase" => new Ems.Modules.Purchase.Infrastructure.Persistence.PurchaseDbContext(
            Options<Ems.Modules.Purchase.Infrastructure.Persistence.PurchaseDbContext>(), Services),
        "Finance" => new Ems.Modules.Finance.Infrastructure.Persistence.FinanceDbContext(
            Options<Ems.Modules.Finance.Infrastructure.Persistence.FinanceDbContext>(), Services),
        "Inventory" => new Ems.Modules.Inventory.Infrastructure.Persistence.InventoryDbContext(
            Options<Ems.Modules.Inventory.Infrastructure.Persistence.InventoryDbContext>(), Services),
        "Projects" => new Ems.Modules.Projects.Infrastructure.Persistence.ProjectsDbContext(
            Options<Ems.Modules.Projects.Infrastructure.Persistence.ProjectsDbContext>(), Services),
        "Customers" => new Ems.Modules.Customers.Infrastructure.Persistence.CustomersDbContext(
            Options<Ems.Modules.Customers.Infrastructure.Persistence.CustomersDbContext>(), Services),
        "Cases" => new Ems.Modules.Cases.Infrastructure.Persistence.CasesDbContext(
            Options<Ems.Modules.Cases.Infrastructure.Persistence.CasesDbContext>(), Services),
        "Risks" => new Ems.Modules.Risks.Infrastructure.Persistence.RisksDbContext(
            Options<Ems.Modules.Risks.Infrastructure.Persistence.RisksDbContext>(), Services),
        "Training" => new Ems.Modules.Training.Infrastructure.Persistence.TrainingDbContext(
            Options<Ems.Modules.Training.Infrastructure.Persistence.TrainingDbContext>(), Services),
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    private static DbContextOptions<T> Options<T>() where T : DbContext =>
        new DbContextOptionsBuilder<T>().UseSqlServer(FakeConnection).Options;

    [Theory]
    [MemberData(nameof(Contexts))]
    public void Tables_and_columns_match_workbook_06(string contextName)
    {
        // Sổ 06 + bảng mở rộng đã khai báo (kèm căn cứ) trong modelgen.json "extensions"; bảng không khai báo ở đâu vẫn bị báo lỗi.
        var model = Repo.Model.WithExtensions(Repo.Config);
        using var context = Create(contextName);
        var designModel = context.GetService<IDesignTimeModel>().Model;
        var problems = new List<string>();
        Assert.True(designModel.GetEntityTypes().Count() >= 2, "Context không có bảng nào để đối chiếu.");

        foreach (var entityType in designModel.GetEntityTypes())
        {
            var table = entityType.GetTableName()!;
            var schema = entityType.GetSchema()!;
            var definition = model.Find(table);
            if (definition is null)
            {
                problems.Add($"{schema}.{table}: không có trong sổ 06.");
                continue;
            }
            if (definition.Schema != schema) problems.Add($"{table}: schema {schema} ≠ {definition.Schema}.");

            var store = StoreObjectIdentifier.Table(table, schema);
            var columns = entityType.GetProperties().ToDictionary(p => p.GetColumnName(store)!, p => p);

            foreach (var missing in definition.Fields.Select(f => f.Name).Except(columns.Keys))
                problems.Add($"{table}: thiếu cột {missing}.");
            foreach (var extra in columns.Keys.Except(definition.Fields.Select(f => f.Name)))
                problems.Add($"{table}: cột {extra} không có trong sổ 06.");

            foreach (var field in definition.Fields.Where(f => columns.ContainsKey(f.Name)))
            {
                var property = columns[field.Name];
                if (property.IsNullable == field.Required)
                    problems.Add($"{table}.{field.Name}: bắt buộc={!property.IsNullable}, sổ 06={field.Required}.");

                var expected = Normalize(field.SqlType);
                var actual = Normalize(property.GetRelationalTypeMapping().StoreType);
                if (expected != actual) problems.Add($"{table}.{field.Name}: kiểu {actual}, sổ 06 {expected}.");
            }
        }

        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    /// <summary>
    /// Mô hình EF của từng schema phải trùng ảnh chụp migration cuối: đổi cấu hình/sinh lại mã mà quên tạo migration và script
    /// deploy/sql/&lt;nn&gt;_&lt;Schema&gt;.sql thì CSDL triển khai lệch mã – test đỏ.
    /// </summary>
    [Theory]
    [MemberData(nameof(Contexts))]
    public void Migrations_are_up_to_date_with_model(string contextName)
    {
        using var context = Create(contextName);
        Assert.False(context.Database.HasPendingModelChanges(),
            $"{contextName}: mô hình đổi nhưng chưa có migration – chạy dotnet ef migrations add rồi migrations script --idempotent.");
    }

    /// <summary>datetimeoffset(7) là mặc định của SQL Server = datetimeoffset.</summary>
    private static string Normalize(string type) => type.ToLowerInvariant().Replace("datetimeoffset(7)", "datetimeoffset").Replace(" ", "");
}
