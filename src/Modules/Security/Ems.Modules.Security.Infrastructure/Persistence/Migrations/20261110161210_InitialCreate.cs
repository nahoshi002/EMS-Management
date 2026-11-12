using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Security.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "Security");

            migrationBuilder.CreateTable(
                name: "Permission",
                schema: "Security",
                columns: table => new
                {
                    Permission_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Permission_Code = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Permission_Resource = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Permission_Action = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Permission_Sensitive_Field = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Permission_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Permission_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Permission_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Permission_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Permission_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Permission", x => x.Permission_ID);
                    table.UniqueConstraint("AK_Permission_Company_ID_Permission_ID", x => new { x.Company_ID, x.Permission_ID });
                });

            migrationBuilder.CreateTable(
                name: "Role",
                schema: "Security",
                columns: table => new
                {
                    Role_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Role_Code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Role_Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Role_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Role_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Role_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Role_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Role_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Role_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Role", x => x.Role_ID);
                    table.UniqueConstraint("AK_Role_Company_ID_Role_ID", x => new { x.Company_ID, x.Role_ID });
                });

            migrationBuilder.CreateTable(
                name: "User",
                schema: "Security",
                columns: table => new
                {
                    User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    User_Login_Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    User_Identity_Subject = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    User_Type = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    User_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    User_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    User_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    User_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    User_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    User_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_User", x => x.User_ID);
                    table.UniqueConstraint("AK_User_Company_ID_User_ID", x => new { x.Company_ID, x.User_ID });
                });

            migrationBuilder.CreateTable(
                name: "Role_Permission",
                schema: "Security",
                columns: table => new
                {
                    Role_Permission_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Role_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Permission_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Role_Permission_Scope_Policy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Role_Permission_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Role_Permission_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Role_Permission_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Role_Permission_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Role_Permission_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Role_Permission", x => x.Role_Permission_ID);
                    table.ForeignKey(
                        name: "FK_Role_Permission_Permission_Company_ID_Permission_ID",
                        columns: x => new { x.Company_ID, x.Permission_ID },
                        principalSchema: "Security",
                        principalTable: "Permission",
                        principalColumns: new[] { "Company_ID", "Permission_ID" });
                    table.ForeignKey(
                        name: "FK_Role_Permission_Role_Company_ID_Role_ID",
                        columns: x => new { x.Company_ID, x.Role_ID },
                        principalSchema: "Security",
                        principalTable: "Role",
                        principalColumns: new[] { "Company_ID", "Role_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Session_Revocation",
                schema: "Security",
                columns: table => new
                {
                    Session_Revocation_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Session_Revocation_Revoked_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Session_Revocation_Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Session_Revocation_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Session_Revocation_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Session_Revocation", x => x.Session_Revocation_ID);
                    table.ForeignKey(
                        name: "FK_Session_Revocation_User_Company_ID_User_ID",
                        columns: x => new { x.Company_ID, x.User_ID },
                        principalSchema: "Security",
                        principalTable: "User",
                        principalColumns: new[] { "Company_ID", "User_ID" });
                });

            migrationBuilder.CreateTable(
                name: "User_Role",
                schema: "Security",
                columns: table => new
                {
                    User_Role_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Role_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    User_Role_Scope_Type = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    User_Role_Scope_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    User_Role_Effective_From = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    User_Role_Effective_To = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    User_Role_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    User_Role_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    User_Role_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    User_Role_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    User_Role_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_User_Role", x => x.User_Role_ID);
                    table.ForeignKey(
                        name: "FK_User_Role_Role_Company_ID_Role_ID",
                        columns: x => new { x.Company_ID, x.Role_ID },
                        principalSchema: "Security",
                        principalTable: "Role",
                        principalColumns: new[] { "Company_ID", "Role_ID" });
                    table.ForeignKey(
                        name: "FK_User_Role_User_Company_ID_User_ID",
                        columns: x => new { x.Company_ID, x.User_ID },
                        principalSchema: "Security",
                        principalTable: "User",
                        principalColumns: new[] { "Company_ID", "User_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Permission_Company_ID_Permission_Code",
                schema: "Security",
                table: "Permission",
                columns: new[] { "Company_ID", "Permission_Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Role_Company_ID_Role_Code",
                schema: "Security",
                table: "Role",
                columns: new[] { "Company_ID", "Role_Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Role_Permission_Company_ID_Permission_ID",
                schema: "Security",
                table: "Role_Permission",
                columns: new[] { "Company_ID", "Permission_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Role_Permission_Company_ID_Role_ID_Permission_ID",
                schema: "Security",
                table: "Role_Permission",
                columns: new[] { "Company_ID", "Role_ID", "Permission_ID" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Session_Revocation_Company_ID_User_ID",
                schema: "Security",
                table: "Session_Revocation",
                columns: new[] { "Company_ID", "User_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Session_Revocation_User_ID_Session_Revocation_Revoked_At",
                schema: "Security",
                table: "Session_Revocation",
                columns: new[] { "User_ID", "Session_Revocation_Revoked_At" });

            migrationBuilder.CreateIndex(
                name: "IX_User_Company_ID_Employee_ID",
                schema: "Security",
                table: "User",
                columns: new[] { "Company_ID", "Employee_ID" },
                unique: true,
                filter: "[Employee_ID] IS NOT NULL AND [User_Status] = N'Active'");

            migrationBuilder.CreateIndex(
                name: "IX_User_Company_ID_User_Login_Name",
                schema: "Security",
                table: "User",
                columns: new[] { "Company_ID", "User_Login_Name" });

            migrationBuilder.CreateIndex(
                name: "IX_User_Role_Company_ID_Role_ID",
                schema: "Security",
                table: "User_Role",
                columns: new[] { "Company_ID", "Role_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_User_Role_Company_ID_User_ID",
                schema: "Security",
                table: "User_Role",
                columns: new[] { "Company_ID", "User_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_User_Role_User_ID_User_Role_Effective_From",
                schema: "Security",
                table: "User_Role",
                columns: new[] { "User_ID", "User_Role_Effective_From" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Role_Permission",
                schema: "Security");

            migrationBuilder.DropTable(
                name: "Session_Revocation",
                schema: "Security");

            migrationBuilder.DropTable(
                name: "User_Role",
                schema: "Security");

            migrationBuilder.DropTable(
                name: "Permission",
                schema: "Security");

            migrationBuilder.DropTable(
                name: "Role",
                schema: "Security");

            migrationBuilder.DropTable(
                name: "User",
                schema: "Security");
        }
    }
}
