using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Projects.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "Project");

            migrationBuilder.CreateTable(
                name: "Project",
                schema: "Project",
                columns: table => new
                {
                    Project_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Project_Code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Project_Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Owner_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Project_Start_Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Project_End_Date = table.Column<DateOnly>(type: "date", nullable: true),
                    Project_Baseline_Version = table.Column<int>(type: "int", nullable: false),
                    Project_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Project_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Project_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Project_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Project_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Project_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Project", x => x.Project_ID);
                    table.UniqueConstraint("AK_Project_Company_ID_Project_ID", x => new { x.Company_ID, x.Project_ID });
                });

            migrationBuilder.CreateTable(
                name: "Project_Labor_Rate",
                schema: "Project",
                columns: table => new
                {
                    Project_Labor_Rate_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Position_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Project_Labor_Rate_Hourly_Rate = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Project_Labor_Rate_Currency_Code = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    Project_Labor_Rate_Effective_From = table.Column<DateOnly>(type: "date", nullable: false),
                    Project_Labor_Rate_Effective_To = table.Column<DateOnly>(type: "date", nullable: true),
                    Project_Labor_Rate_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Project_Labor_Rate_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Project_Labor_Rate_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Project_Labor_Rate_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Project_Labor_Rate_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Project_Labor_Rate", x => x.Project_Labor_Rate_ID);
                });

            migrationBuilder.CreateTable(
                name: "Project_Baseline",
                schema: "Project",
                columns: table => new
                {
                    Project_Baseline_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Project_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Project_Baseline_Version_Number = table.Column<int>(type: "int", nullable: false),
                    Project_Baseline_Objective = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    Project_Baseline_Scope = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    Project_Baseline_Deliverables = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    Project_Baseline_Start_Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Project_Baseline_End_Date = table.Column<DateOnly>(type: "date", nullable: true),
                    Project_Baseline_Budget_Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    Project_Baseline_Currency_Code = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: true),
                    Project_Baseline_Plan_Snapshot = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Project_Baseline_Change_Reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Project_Baseline_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Project_Baseline_Approved_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Project_Baseline_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Project_Baseline_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Project_Baseline_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Project_Baseline_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Project_Baseline_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Project_Baseline", x => x.Project_Baseline_ID);
                    table.ForeignKey(
                        name: "FK_Project_Baseline_Project_Company_ID_Project_ID",
                        columns: x => new { x.Company_ID, x.Project_ID },
                        principalSchema: "Project",
                        principalTable: "Project",
                        principalColumns: new[] { "Company_ID", "Project_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Project_Milestone",
                schema: "Project",
                columns: table => new
                {
                    Project_Milestone_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Project_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Project_Milestone_Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Project_Milestone_Due_Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Project_Milestone_Acceptance_Result = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Document_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Project_Milestone_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Project_Milestone_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Project_Milestone_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Project_Milestone_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Project_Milestone_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Project_Milestone_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Project_Milestone", x => x.Project_Milestone_ID);
                    table.ForeignKey(
                        name: "FK_Project_Milestone_Project_Company_ID_Project_ID",
                        columns: x => new { x.Company_ID, x.Project_ID },
                        principalSchema: "Project",
                        principalTable: "Project",
                        principalColumns: new[] { "Company_ID", "Project_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Project_Task",
                schema: "Project",
                columns: table => new
                {
                    Project_Task_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Project_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Parent_Task_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Project_Task_Name = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Owner_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Project_Task_Due_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Project_Task_Progress = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    Project_Task_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Project_Task_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Project_Task_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Project_Task_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Project_Task_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Project_Task_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Project_Task", x => x.Project_Task_ID);
                    table.UniqueConstraint("AK_Project_Task_Company_ID_Project_Task_ID", x => new { x.Company_ID, x.Project_Task_ID });
                    table.ForeignKey(
                        name: "FK_Project_Task_Project_Company_ID_Project_ID",
                        columns: x => new { x.Company_ID, x.Project_ID },
                        principalSchema: "Project",
                        principalTable: "Project",
                        principalColumns: new[] { "Company_ID", "Project_ID" });
                    table.ForeignKey(
                        name: "FK_Project_Task_Project_Task_Company_ID_Parent_Task_ID",
                        columns: x => new { x.Company_ID, x.Parent_Task_ID },
                        principalSchema: "Project",
                        principalTable: "Project_Task",
                        principalColumns: new[] { "Company_ID", "Project_Task_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Project_Task_Dependency",
                schema: "Project",
                columns: table => new
                {
                    Project_Task_Dependency_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Predecessor_Task_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Successor_Task_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Project_Task_Dependency_Type = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Project_Task_Dependency_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Project_Task_Dependency_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Project_Task_Dependency_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Project_Task_Dependency_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Project_Task_Dependency_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Project_Task_Dependency_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Project_Task_Dependency", x => x.Project_Task_Dependency_ID);
                    table.ForeignKey(
                        name: "FK_Project_Task_Dependency_Project_Task_Company_ID_Predecessor_Task_ID",
                        columns: x => new { x.Company_ID, x.Predecessor_Task_ID },
                        principalSchema: "Project",
                        principalTable: "Project_Task",
                        principalColumns: new[] { "Company_ID", "Project_Task_ID" });
                    table.ForeignKey(
                        name: "FK_Project_Task_Dependency_Project_Task_Company_ID_Successor_Task_ID",
                        columns: x => new { x.Company_ID, x.Successor_Task_ID },
                        principalSchema: "Project",
                        principalTable: "Project_Task",
                        principalColumns: new[] { "Company_ID", "Project_Task_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Project_Task_Update",
                schema: "Project",
                columns: table => new
                {
                    Project_Task_Update_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Project_Task_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Project_Task_Update_Kind = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Project_Task_Update_Progress = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: true),
                    Project_Task_Update_Note = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    Related_Update_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Project_Task_Update_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Project_Task_Update_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Project_Task_Update_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Project_Task_Update_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Project_Task_Update_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Project_Task_Update", x => x.Project_Task_Update_ID);
                    table.UniqueConstraint("AK_Project_Task_Update_Company_ID_Project_Task_Update_ID", x => new { x.Company_ID, x.Project_Task_Update_ID });
                    table.ForeignKey(
                        name: "FK_Project_Task_Update_Project_Task_Company_ID_Project_Task_ID",
                        columns: x => new { x.Company_ID, x.Project_Task_ID },
                        principalSchema: "Project",
                        principalTable: "Project_Task",
                        principalColumns: new[] { "Company_ID", "Project_Task_ID" });
                    table.ForeignKey(
                        name: "FK_Project_Task_Update_Project_Task_Update_Company_ID_Related_Update_ID",
                        columns: x => new { x.Company_ID, x.Related_Update_ID },
                        principalSchema: "Project",
                        principalTable: "Project_Task_Update",
                        principalColumns: new[] { "Company_ID", "Project_Task_Update_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Timesheet",
                schema: "Project",
                columns: table => new
                {
                    Timesheet_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Project_Task_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Timesheet_Work_Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Timesheet_Minutes = table.Column<int>(type: "int", nullable: false),
                    Timesheet_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Timesheet_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Timesheet_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Timesheet_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Timesheet_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Timesheet_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Timesheet", x => x.Timesheet_ID);
                    table.ForeignKey(
                        name: "FK_Timesheet_Project_Task_Company_ID_Project_Task_ID",
                        columns: x => new { x.Company_ID, x.Project_Task_ID },
                        principalSchema: "Project",
                        principalTable: "Project_Task",
                        principalColumns: new[] { "Company_ID", "Project_Task_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Project_Company_ID_Project_Code",
                schema: "Project",
                table: "Project",
                columns: new[] { "Company_ID", "Project_Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Project_Owner_User_ID",
                schema: "Project",
                table: "Project",
                column: "Owner_User_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Project_Baseline_Company_ID_Project_ID_Project_Baseline_Version_Number",
                schema: "Project",
                table: "Project_Baseline",
                columns: new[] { "Company_ID", "Project_ID", "Project_Baseline_Version_Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Project_Labor_Rate_Position_ID",
                schema: "Project",
                table: "Project_Labor_Rate",
                column: "Position_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Project_Labor_Rate_Position_ID_Project_Labor_Rate_Effective_From",
                schema: "Project",
                table: "Project_Labor_Rate",
                columns: new[] { "Position_ID", "Project_Labor_Rate_Effective_From" });

            migrationBuilder.CreateIndex(
                name: "IX_Project_Milestone_Company_ID_Project_ID",
                schema: "Project",
                table: "Project_Milestone",
                columns: new[] { "Company_ID", "Project_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Project_Milestone_Document_ID",
                schema: "Project",
                table: "Project_Milestone",
                column: "Document_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Project_Task_Company_ID_Parent_Task_ID",
                schema: "Project",
                table: "Project_Task",
                columns: new[] { "Company_ID", "Parent_Task_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Project_Task_Company_ID_Project_ID",
                schema: "Project",
                table: "Project_Task",
                columns: new[] { "Company_ID", "Project_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Project_Task_Owner_User_ID",
                schema: "Project",
                table: "Project_Task",
                column: "Owner_User_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Project_Task_Dependency_Company_ID_Predecessor_Task_ID",
                schema: "Project",
                table: "Project_Task_Dependency",
                columns: new[] { "Company_ID", "Predecessor_Task_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Project_Task_Dependency_Company_ID_Successor_Task_ID",
                schema: "Project",
                table: "Project_Task_Dependency",
                columns: new[] { "Company_ID", "Successor_Task_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Project_Task_Update_Company_ID_Project_Task_ID",
                schema: "Project",
                table: "Project_Task_Update",
                columns: new[] { "Company_ID", "Project_Task_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Project_Task_Update_Company_ID_Related_Update_ID",
                schema: "Project",
                table: "Project_Task_Update",
                columns: new[] { "Company_ID", "Related_Update_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Timesheet_Company_ID_Project_Task_ID",
                schema: "Project",
                table: "Timesheet",
                columns: new[] { "Company_ID", "Project_Task_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Timesheet_Employee_ID",
                schema: "Project",
                table: "Timesheet",
                column: "Employee_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Timesheet_Employee_ID_Timesheet_Work_Date",
                schema: "Project",
                table: "Timesheet",
                columns: new[] { "Employee_ID", "Timesheet_Work_Date" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Project_Baseline",
                schema: "Project");

            migrationBuilder.DropTable(
                name: "Project_Labor_Rate",
                schema: "Project");

            migrationBuilder.DropTable(
                name: "Project_Milestone",
                schema: "Project");

            migrationBuilder.DropTable(
                name: "Project_Task_Dependency",
                schema: "Project");

            migrationBuilder.DropTable(
                name: "Project_Task_Update",
                schema: "Project");

            migrationBuilder.DropTable(
                name: "Timesheet",
                schema: "Project");

            migrationBuilder.DropTable(
                name: "Project_Task",
                schema: "Project");

            migrationBuilder.DropTable(
                name: "Project",
                schema: "Project");
        }
    }
}
