using Ems.BuildingBlocks.Infrastructure.Persistence;
using Ems.BuildingBlocks.Infrastructure.Security;
using Ems.Modules.Organization.Infrastructure.Persistence;
using Ems.Modules.Security.Infrastructure.Persistence;
using Ems.UnitTests.Support;
using Microsoft.EntityFrameworkCore;

namespace Ems.UnitTests.Core;

/// <summary>
/// Kiểm tra DDL sinh ra khớp quy ước sổ 06 mà không cần SQL Server (GenerateCreateScript không mở kết nối).
/// </summary>
public class PersistenceModelTests
{
    private const string FakeConnection = "Server=localhost;Database=EMS_ModelOnly;Trusted_Connection=True;TrustServerCertificate=True";

    private static readonly EmsDbContextServices Services = new(new AnonymousCurrentUser(), TimeProvider.System, new FixedCorrelation());

    private static string Script<TContext>(Func<DbContextOptions<TContext>, EmsDbContextServices, TContext> create) where TContext : DbContext
    {
        var options = new DbContextOptionsBuilder<TContext>().UseSqlServer(FakeConnection).Options;
        using var context = create(options, Services);
        return context.Database.GenerateCreateScript();
    }

    [Theory]
    [InlineData("ParentDepartmentId", "Parent_Department_Id")]
    [InlineData("ValidUntilAt", "Valid_Until_At")]
    [InlineData("SLAPolicy", "SLA_Policy")]
    [InlineData("UserRole", "User_Role")]
    public void ToPascalSnake_follows_workbook_06(string input, string expected) =>
        Assert.Equal(expected, EmsNamingConvention.ToPascalSnake(input));

    [Fact]
    public void Organization_tables_use_workbook_06_names_and_company_scoped_foreign_keys()
    {
        var sql = Script<OrganizationDbContext>((o, s) => new OrganizationDbContext(o, s));

        Assert.Contains("CREATE TABLE [Organization].[Department]", sql);
        Assert.Contains("[Department_ID] uniqueidentifier NOT NULL", sql);
        Assert.Contains("[Company_ID] uniqueidentifier NOT NULL", sql);
        Assert.Contains("[Parent_Department_ID] uniqueidentifier NULL", sql);
        Assert.Contains("[Department_Code] nvarchar(30) NOT NULL", sql);
        Assert.Contains("[Department_Effective_From] date NOT NULL", sql);
        Assert.Contains("[Manager_Employee_ID] uniqueidentifier NULL", sql);
        Assert.Contains("[Department_Status] nvarchar(30) NOT NULL", sql);
        Assert.Contains("[Department_Created_By_User_ID] uniqueidentifier NULL", sql);
        Assert.Contains("[Department_Row_Version] rowversion NOT NULL", sql);
        // BR-DATA-01: FK ghép (Company_ID, FK) → (Company_ID, PK).
        Assert.Contains("FOREIGN KEY ([Company_ID], [Parent_Department_ID]) REFERENCES [Organization].[Department] ([Company_ID], [Department_ID])", sql);
        // AGENTS.md quy tắc 10: không cascade delete.
        Assert.DoesNotContain("ON DELETE CASCADE", sql);
        // Bảng dùng chung không nằm trong migration của phân hệ.
        Assert.DoesNotContain("Audit_Log", sql);
        Assert.DoesNotContain("Outbox_Event", sql);
    }

    [Fact]
    public void Security_tables_quote_reserved_names_and_enforce_one_active_account_per_employee()
    {
        var sql = Script<SecurityDbContext>((o, s) => new SecurityDbContext(o, s));

        Assert.Contains("CREATE TABLE [Security].[User]", sql);
        Assert.Contains("[User_Login_Name] nvarchar(200) NOT NULL", sql);
        Assert.Contains("[Employee_ID] uniqueidentifier NULL", sql);
        Assert.Contains("CREATE TABLE [Security].[User_Role]", sql);
        Assert.Contains("[User_Role_Scope_ID] uniqueidentifier NULL", sql);
        Assert.Contains("[User_ID] uniqueidentifier NOT NULL", sql);
        Assert.Contains("CREATE TABLE [Security].[Session_Revocation]", sql);
        Assert.Contains("[Session_Revocation_Revoked_At] datetimeoffset NOT NULL", sql);
        Assert.DoesNotContain("Session_Revocation_Row_Version", sql); // bảng chỉ thêm
        Assert.Contains("WHERE [Employee_ID] IS NOT NULL AND [User_Status] = N'Active'", sql); // FR-IAM-001
        Assert.DoesNotContain("ON DELETE CASCADE", sql);
    }

    [Fact]
    public void Shared_context_owns_audit_and_outbox_tables()
    {
        var sql = Script<SharedDbContext>((o, s) => new SharedDbContext(o, s));

        Assert.Contains("CREATE TABLE [Platform].[Audit_Log]", sql);
        Assert.Contains("[Actor_User_ID] uniqueidentifier NULL", sql);
        Assert.Contains("[Audit_Log_Before_After] nvarchar(max) NULL", sql);
        Assert.Contains("CREATE TABLE [Communication].[Outbox_Event]", sql);
        Assert.Contains("[Outbox_Event_Deduplication_Key] nvarchar(300) NOT NULL", sql);
        Assert.Contains("[Outbox_Event_Lease_Until] datetimeoffset NULL", sql);
    }
}
