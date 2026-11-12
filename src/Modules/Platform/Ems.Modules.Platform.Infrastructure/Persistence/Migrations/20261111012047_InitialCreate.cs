using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "Platform");

            migrationBuilder.CreateTable(
                name: "Workflow_Definition",
                schema: "Platform",
                columns: table => new
                {
                    Workflow_Definition_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Workflow_Definition_Code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Workflow_Definition_Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Workflow_Definition_Resource_Type = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Workflow_Definition_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Workflow_Definition_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Workflow_Definition_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Workflow_Definition_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Workflow_Definition_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Workflow_Definition_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Workflow_Definition", x => x.Workflow_Definition_ID);
                    table.UniqueConstraint("AK_Workflow_Definition_Company_ID_Workflow_Definition_ID", x => new { x.Company_ID, x.Workflow_Definition_ID });
                });

            migrationBuilder.CreateTable(
                name: "Workflow_Version",
                schema: "Platform",
                columns: table => new
                {
                    Workflow_Version_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Workflow_Definition_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Workflow_Version_Version_Number = table.Column<int>(type: "int", nullable: false),
                    Workflow_Version_Definition = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Workflow_Version_Effective_From = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Workflow_Version_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Workflow_Version_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Workflow_Version_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Workflow_Version_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Workflow_Version_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Workflow_Version_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Workflow_Version", x => x.Workflow_Version_ID);
                    table.UniqueConstraint("AK_Workflow_Version_Company_ID_Workflow_Version_ID", x => new { x.Company_ID, x.Workflow_Version_ID });
                    table.ForeignKey(
                        name: "FK_Workflow_Version_Workflow_Definition_Company_ID_Workflow_Definition_ID",
                        columns: x => new { x.Company_ID, x.Workflow_Definition_ID },
                        principalSchema: "Platform",
                        principalTable: "Workflow_Definition",
                        principalColumns: new[] { "Company_ID", "Workflow_Definition_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Workflow_Instance",
                schema: "Platform",
                columns: table => new
                {
                    Workflow_Instance_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Workflow_Version_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Workflow_Instance_Resource_Type = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Workflow_Instance_Resource_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Workflow_Instance_Resource_Version = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Workflow_Instance_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Workflow_Instance_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Workflow_Instance_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Workflow_Instance_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Workflow_Instance_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Workflow_Instance_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Workflow_Instance", x => x.Workflow_Instance_ID);
                    table.UniqueConstraint("AK_Workflow_Instance_Company_ID_Workflow_Instance_ID", x => new { x.Company_ID, x.Workflow_Instance_ID });
                    table.ForeignKey(
                        name: "FK_Workflow_Instance_Workflow_Version_Company_ID_Workflow_Version_ID",
                        columns: x => new { x.Company_ID, x.Workflow_Version_ID },
                        principalSchema: "Platform",
                        principalTable: "Workflow_Version",
                        principalColumns: new[] { "Company_ID", "Workflow_Version_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Workflow_Task",
                schema: "Platform",
                columns: table => new
                {
                    Workflow_Task_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Workflow_Instance_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Assigned_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Delegation_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Workflow_Task_Step_Code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Workflow_Task_Decision = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    Workflow_Task_Reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Workflow_Task_Decided_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Workflow_Task_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Workflow_Task_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Workflow_Task_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Workflow_Task_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Workflow_Task_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Workflow_Task_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Workflow_Task", x => x.Workflow_Task_ID);
                    table.ForeignKey(
                        name: "FK_Workflow_Task_Workflow_Instance_Company_ID_Workflow_Instance_ID",
                        columns: x => new { x.Company_ID, x.Workflow_Instance_ID },
                        principalSchema: "Platform",
                        principalTable: "Workflow_Instance",
                        principalColumns: new[] { "Company_ID", "Workflow_Instance_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Workflow_Definition_Company_ID_Workflow_Definition_Code",
                schema: "Platform",
                table: "Workflow_Definition",
                columns: new[] { "Company_ID", "Workflow_Definition_Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Workflow_Instance_Company_ID_Workflow_Version_ID",
                schema: "Platform",
                table: "Workflow_Instance",
                columns: new[] { "Company_ID", "Workflow_Version_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Workflow_Instance_Workflow_Instance_Resource_Type_Workflow_Instance_Resource_ID",
                schema: "Platform",
                table: "Workflow_Instance",
                columns: new[] { "Workflow_Instance_Resource_Type", "Workflow_Instance_Resource_ID" });

            migrationBuilder.CreateIndex(
                name: "UX_Workflow_Instance_Running_Resource",
                schema: "Platform",
                table: "Workflow_Instance",
                columns: new[] { "Company_ID", "Workflow_Instance_Resource_Type", "Workflow_Instance_Resource_ID" },
                unique: true,
                filter: "[Workflow_Instance_Status] IN (N'Draft', N'Submitted', N'In_Review')");

            migrationBuilder.CreateIndex(
                name: "IX_Workflow_Task_Assigned_User_ID",
                schema: "Platform",
                table: "Workflow_Task",
                column: "Assigned_User_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Workflow_Task_Assigned_User_ID_Workflow_Task_Status",
                schema: "Platform",
                table: "Workflow_Task",
                columns: new[] { "Assigned_User_ID", "Workflow_Task_Status" });

            migrationBuilder.CreateIndex(
                name: "IX_Workflow_Task_Company_ID_Workflow_Instance_ID",
                schema: "Platform",
                table: "Workflow_Task",
                columns: new[] { "Company_ID", "Workflow_Instance_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Workflow_Task_Delegation_ID",
                schema: "Platform",
                table: "Workflow_Task",
                column: "Delegation_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Workflow_Version_Company_ID_Workflow_Definition_ID_Workflow_Version_Version_Number",
                schema: "Platform",
                table: "Workflow_Version",
                columns: new[] { "Company_ID", "Workflow_Definition_ID", "Workflow_Version_Version_Number" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Workflow_Task",
                schema: "Platform");

            migrationBuilder.DropTable(
                name: "Workflow_Instance",
                schema: "Platform");

            migrationBuilder.DropTable(
                name: "Workflow_Version",
                schema: "Platform");

            migrationBuilder.DropTable(
                name: "Workflow_Definition",
                schema: "Platform");
        }
    }
}
