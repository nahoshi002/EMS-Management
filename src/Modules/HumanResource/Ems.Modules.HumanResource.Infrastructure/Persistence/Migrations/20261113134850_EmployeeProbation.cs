using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.HumanResource.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EmployeeProbation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_Employee_Evaluation_Company_ID_Employee_Evaluation_ID",
                schema: "Human_Resource",
                table: "Employee_Evaluation",
                columns: new[] { "Company_ID", "Employee_Evaluation_ID" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_Employee_Decision_Company_ID_Employee_Decision_ID",
                schema: "Human_Resource",
                table: "Employee_Decision",
                columns: new[] { "Company_ID", "Employee_Decision_ID" });

            migrationBuilder.CreateTable(
                name: "Employee_Probation",
                schema: "Human_Resource",
                columns: table => new
                {
                    Employee_Probation_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Mentor_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_Probation_Start_Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Employee_Probation_Planned_End_Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Employee_Probation_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Employee_Evaluation_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Employee_Decision_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Employee_Probation_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Employee_Probation_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Employee_Probation_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Employee_Probation_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Employee_Probation_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Employee_Probation", x => x.Employee_Probation_ID);
                    table.UniqueConstraint("AK_Employee_Probation_Company_ID_Employee_Probation_ID", x => new { x.Company_ID, x.Employee_Probation_ID });
                    table.ForeignKey(
                        name: "FK_Employee_Probation_Employee_Company_ID_Employee_ID",
                        columns: x => new { x.Company_ID, x.Employee_ID },
                        principalSchema: "Human_Resource",
                        principalTable: "Employee",
                        principalColumns: new[] { "Company_ID", "Employee_ID" });
                    table.ForeignKey(
                        name: "FK_Employee_Probation_Employee_Decision_Company_ID_Employee_Decision_ID",
                        columns: x => new { x.Company_ID, x.Employee_Decision_ID },
                        principalSchema: "Human_Resource",
                        principalTable: "Employee_Decision",
                        principalColumns: new[] { "Company_ID", "Employee_Decision_ID" });
                    table.ForeignKey(
                        name: "FK_Employee_Probation_Employee_Evaluation_Company_ID_Employee_Evaluation_ID",
                        columns: x => new { x.Company_ID, x.Employee_Evaluation_ID },
                        principalSchema: "Human_Resource",
                        principalTable: "Employee_Evaluation",
                        principalColumns: new[] { "Company_ID", "Employee_Evaluation_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Onboarding_Task",
                schema: "Human_Resource",
                columns: table => new
                {
                    Onboarding_Task_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_Probation_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Owner_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Onboarding_Task_Type = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Onboarding_Task_Due_Date = table.Column<DateOnly>(type: "date", nullable: true),
                    Onboarding_Task_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Evidence_Document_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Onboarding_Task_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Onboarding_Task_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Onboarding_Task_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Onboarding_Task_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Onboarding_Task_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Onboarding_Task", x => x.Onboarding_Task_ID);
                    table.ForeignKey(
                        name: "FK_Onboarding_Task_Employee_Probation_Company_ID_Employee_Probation_ID",
                        columns: x => new { x.Company_ID, x.Employee_Probation_ID },
                        principalSchema: "Human_Resource",
                        principalTable: "Employee_Probation",
                        principalColumns: new[] { "Company_ID", "Employee_Probation_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Employee_Probation_Company_ID_Employee_Decision_ID",
                schema: "Human_Resource",
                table: "Employee_Probation",
                columns: new[] { "Company_ID", "Employee_Decision_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Employee_Probation_Company_ID_Employee_Evaluation_ID",
                schema: "Human_Resource",
                table: "Employee_Probation",
                columns: new[] { "Company_ID", "Employee_Evaluation_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Employee_Probation_Company_ID_Employee_ID",
                schema: "Human_Resource",
                table: "Employee_Probation",
                columns: new[] { "Company_ID", "Employee_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Employee_Probation_Mentor_User_ID",
                schema: "Human_Resource",
                table: "Employee_Probation",
                column: "Mentor_User_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Onboarding_Task_Company_ID_Employee_Probation_ID",
                schema: "Human_Resource",
                table: "Onboarding_Task",
                columns: new[] { "Company_ID", "Employee_Probation_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Onboarding_Task_Evidence_Document_ID",
                schema: "Human_Resource",
                table: "Onboarding_Task",
                column: "Evidence_Document_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Onboarding_Task_Owner_User_ID",
                schema: "Human_Resource",
                table: "Onboarding_Task",
                column: "Owner_User_ID");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Onboarding_Task",
                schema: "Human_Resource");

            migrationBuilder.DropTable(
                name: "Employee_Probation",
                schema: "Human_Resource");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Employee_Evaluation_Company_ID_Employee_Evaluation_ID",
                schema: "Human_Resource",
                table: "Employee_Evaluation");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Employee_Decision_Company_ID_Employee_Decision_ID",
                schema: "Human_Resource",
                table: "Employee_Decision");
        }
    }
}
