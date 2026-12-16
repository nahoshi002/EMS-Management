using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Organization.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OrganizationChangePlan : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Organization_Change_Plan",
                schema: "Organization",
                columns: table => new
                {
                    Organization_Change_Plan_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Department_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Organization_Change_Plan_Type = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    New_Parent_Department_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Organization_Change_Plan_New_Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Organization_Change_Plan_Effective_Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Organization_Change_Plan_Reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Organization_Change_Plan_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Old_Parent_Department_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Organization_Change_Plan_Old_Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Organization_Change_Plan_Applied_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Organization_Change_Plan_Note = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Organization_Change_Plan_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Organization_Change_Plan_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Organization_Change_Plan_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Organization_Change_Plan_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Organization_Change_Plan_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Organization_Change_Plan", x => x.Organization_Change_Plan_ID);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Organization_Change_Plan_Company_ID_Organization_Change_Plan_Status_Organization_Change_Plan_Effective_Date",
                schema: "Organization",
                table: "Organization_Change_Plan",
                columns: new[] { "Company_ID", "Organization_Change_Plan_Status", "Organization_Change_Plan_Effective_Date" });

            migrationBuilder.CreateIndex(
                name: "IX_Organization_Change_Plan_Department_ID",
                schema: "Organization",
                table: "Organization_Change_Plan",
                column: "Department_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Organization_Change_Plan_New_Parent_Department_ID",
                schema: "Organization",
                table: "Organization_Change_Plan",
                column: "New_Parent_Department_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Organization_Change_Plan_Old_Parent_Department_ID",
                schema: "Organization",
                table: "Organization_Change_Plan",
                column: "Old_Parent_Department_ID");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Organization_Change_Plan",
                schema: "Organization");
        }
    }
}
