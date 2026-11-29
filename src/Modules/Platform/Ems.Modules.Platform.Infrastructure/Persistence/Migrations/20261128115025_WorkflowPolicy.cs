using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WorkflowPolicy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Workflow_Policy",
                schema: "Platform",
                columns: table => new
                {
                    Workflow_Policy_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Workflow_Policy_Resource_Type = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Workflow_Policy_Mode = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Workflow_Policy_Max_Levels = table.Column<int>(type: "int", nullable: true),
                    Workflow_Policy_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Workflow_Policy_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Workflow_Policy_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Workflow_Policy_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Workflow_Policy_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Workflow_Policy", x => x.Workflow_Policy_ID);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Workflow_Policy_Company_ID_Workflow_Policy_Resource_Type",
                schema: "Platform",
                table: "Workflow_Policy",
                columns: new[] { "Company_ID", "Workflow_Policy_Resource_Type" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Workflow_Policy",
                schema: "Platform");
        }
    }
}
