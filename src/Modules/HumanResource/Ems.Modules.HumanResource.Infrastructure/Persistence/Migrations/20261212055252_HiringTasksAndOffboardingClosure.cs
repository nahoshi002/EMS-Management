using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.HumanResource.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class HiringTasksAndOffboardingClosure : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Employee_Hiring_Task",
                schema: "Human_Resource",
                columns: table => new
                {
                    Employee_Hiring_Task_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Owner_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_Hiring_Task_Type = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Employee_Hiring_Task_Due_Date = table.Column<DateOnly>(type: "date", nullable: true),
                    Employee_Hiring_Task_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Evidence_Document_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Employee_Hiring_Task_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Employee_Hiring_Task_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Employee_Hiring_Task_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Employee_Hiring_Task_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Employee_Hiring_Task_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Employee_Hiring_Task", x => x.Employee_Hiring_Task_ID);
                    table.ForeignKey(
                        name: "FK_Employee_Hiring_Task_Employee_Company_ID_Employee_ID",
                        columns: x => new { x.Company_ID, x.Employee_ID },
                        principalSchema: "Human_Resource",
                        principalTable: "Employee",
                        principalColumns: new[] { "Company_ID", "Employee_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Offboarding_Closure",
                schema: "Human_Resource",
                columns: table => new
                {
                    Offboarding_Closure_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_Decision_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Offboarding_Closure_Closed_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Offboarding_Closure_Note = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Offboarding_Closure_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Offboarding_Closure_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Offboarding_Closure_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Offboarding_Closure_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Offboarding_Closure_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Offboarding_Closure", x => x.Offboarding_Closure_ID);
                    table.ForeignKey(
                        name: "FK_Offboarding_Closure_Employee_Company_ID_Employee_ID",
                        columns: x => new { x.Company_ID, x.Employee_ID },
                        principalSchema: "Human_Resource",
                        principalTable: "Employee",
                        principalColumns: new[] { "Company_ID", "Employee_ID" });
                    table.ForeignKey(
                        name: "FK_Offboarding_Closure_Employee_Decision_Company_ID_Employee_Decision_ID",
                        columns: x => new { x.Company_ID, x.Employee_Decision_ID },
                        principalSchema: "Human_Resource",
                        principalTable: "Employee_Decision",
                        principalColumns: new[] { "Company_ID", "Employee_Decision_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Employee_Hiring_Task_Company_ID_Employee_ID_Employee_Hiring_Task_Type",
                schema: "Human_Resource",
                table: "Employee_Hiring_Task",
                columns: new[] { "Company_ID", "Employee_ID", "Employee_Hiring_Task_Type" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Employee_Hiring_Task_Company_ID_Owner_User_ID_Employee_Hiring_Task_Status",
                schema: "Human_Resource",
                table: "Employee_Hiring_Task",
                columns: new[] { "Company_ID", "Owner_User_ID", "Employee_Hiring_Task_Status" });

            migrationBuilder.CreateIndex(
                name: "IX_Employee_Hiring_Task_Evidence_Document_ID",
                schema: "Human_Resource",
                table: "Employee_Hiring_Task",
                column: "Evidence_Document_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Employee_Hiring_Task_Owner_User_ID",
                schema: "Human_Resource",
                table: "Employee_Hiring_Task",
                column: "Owner_User_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Offboarding_Closure_Company_ID_Employee_Decision_ID",
                schema: "Human_Resource",
                table: "Offboarding_Closure",
                columns: new[] { "Company_ID", "Employee_Decision_ID" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Offboarding_Closure_Company_ID_Employee_ID",
                schema: "Human_Resource",
                table: "Offboarding_Closure",
                columns: new[] { "Company_ID", "Employee_ID" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Employee_Hiring_Task",
                schema: "Human_Resource");

            migrationBuilder.DropTable(
                name: "Offboarding_Closure",
                schema: "Human_Resource");
        }
    }
}
