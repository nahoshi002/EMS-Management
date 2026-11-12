using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Payroll.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "Payroll");

            migrationBuilder.CreateTable(
                name: "Salary_Policy",
                schema: "Payroll",
                columns: table => new
                {
                    Salary_Policy_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Salary_Policy_Code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Salary_Policy_Version_Number = table.Column<int>(type: "int", nullable: false),
                    Salary_Policy_Effective_From = table.Column<DateOnly>(type: "date", nullable: false),
                    Salary_Policy_Effective_To = table.Column<DateOnly>(type: "date", nullable: true),
                    Salary_Policy_Formula_Definition = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Salary_Policy_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Salary_Policy_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Salary_Policy_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Salary_Policy_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Salary_Policy_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Salary_Policy_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Salary_Policy", x => x.Salary_Policy_ID);
                    table.UniqueConstraint("AK_Salary_Policy_Company_ID_Salary_Policy_ID", x => new { x.Company_ID, x.Salary_Policy_ID });
                });

            migrationBuilder.CreateTable(
                name: "Payroll_Period",
                schema: "Payroll",
                columns: table => new
                {
                    Payroll_Period_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Attendance_Period_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Salary_Policy_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Payroll_Period_Code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Payroll_Period_Version_Number = table.Column<int>(type: "int", nullable: false),
                    Payroll_Period_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Payroll_Period_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Payroll_Period_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Payroll_Period_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Payroll_Period_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Payroll_Period_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Payroll_Period", x => x.Payroll_Period_ID);
                    table.UniqueConstraint("AK_Payroll_Period_Company_ID_Payroll_Period_ID", x => new { x.Company_ID, x.Payroll_Period_ID });
                    table.ForeignKey(
                        name: "FK_Payroll_Period_Salary_Policy_Company_ID_Salary_Policy_ID",
                        columns: x => new { x.Company_ID, x.Salary_Policy_ID },
                        principalSchema: "Payroll",
                        principalTable: "Salary_Policy",
                        principalColumns: new[] { "Company_ID", "Salary_Policy_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Payment_Batch",
                schema: "Payroll",
                columns: table => new
                {
                    Payment_Batch_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Payroll_Period_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Payment_Batch_Number = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Payment_Batch_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Payment_Batch_Reconciled_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Payment_Batch_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Payment_Batch_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Payment_Batch_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Payment_Batch_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Payment_Batch_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Payment_Batch", x => x.Payment_Batch_ID);
                    table.ForeignKey(
                        name: "FK_Payment_Batch_Payroll_Period_Company_ID_Payroll_Period_ID",
                        columns: x => new { x.Company_ID, x.Payroll_Period_ID },
                        principalSchema: "Payroll",
                        principalTable: "Payroll_Period",
                        principalColumns: new[] { "Company_ID", "Payroll_Period_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Payroll_Line",
                schema: "Payroll",
                columns: table => new
                {
                    Payroll_Line_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Payroll_Period_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Payroll_Line_Gross_Amount = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    Payroll_Line_Deduction_Amount = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    Payroll_Line_Net_Amount = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    Payroll_Line_Input_Snapshot = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Payroll_Line_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Payroll_Line_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Payroll_Line_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Payroll_Line_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Payroll_Line_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Payroll_Line", x => x.Payroll_Line_ID);
                    table.UniqueConstraint("AK_Payroll_Line_Company_ID_Payroll_Line_ID", x => new { x.Company_ID, x.Payroll_Line_ID });
                    table.ForeignKey(
                        name: "FK_Payroll_Line_Payroll_Period_Company_ID_Payroll_Period_ID",
                        columns: x => new { x.Company_ID, x.Payroll_Period_ID },
                        principalSchema: "Payroll",
                        principalTable: "Payroll_Period",
                        principalColumns: new[] { "Company_ID", "Payroll_Period_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Payroll_Adjustment",
                schema: "Payroll",
                columns: table => new
                {
                    Payroll_Adjustment_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Payroll_Line_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Payroll_Adjustment_Amount = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    Payroll_Adjustment_Reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Payroll_Adjustment_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Payroll_Adjustment_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Payroll_Adjustment_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Payroll_Adjustment_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Payroll_Adjustment_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Payroll_Adjustment_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Payroll_Adjustment", x => x.Payroll_Adjustment_ID);
                    table.ForeignKey(
                        name: "FK_Payroll_Adjustment_Payroll_Line_Company_ID_Payroll_Line_ID",
                        columns: x => new { x.Company_ID, x.Payroll_Line_ID },
                        principalSchema: "Payroll",
                        principalTable: "Payroll_Line",
                        principalColumns: new[] { "Company_ID", "Payroll_Line_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Payment_Batch_Company_ID_Payment_Batch_Number",
                schema: "Payroll",
                table: "Payment_Batch",
                columns: new[] { "Company_ID", "Payment_Batch_Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Payment_Batch_Company_ID_Payroll_Period_ID",
                schema: "Payroll",
                table: "Payment_Batch",
                columns: new[] { "Company_ID", "Payroll_Period_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Payroll_Adjustment_Company_ID_Payroll_Line_ID",
                schema: "Payroll",
                table: "Payroll_Adjustment",
                columns: new[] { "Company_ID", "Payroll_Line_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Payroll_Line_Company_ID_Payroll_Period_ID_Employee_ID",
                schema: "Payroll",
                table: "Payroll_Line",
                columns: new[] { "Company_ID", "Payroll_Period_ID", "Employee_ID" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Payroll_Line_Employee_ID",
                schema: "Payroll",
                table: "Payroll_Line",
                column: "Employee_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Payroll_Period_Attendance_Period_ID",
                schema: "Payroll",
                table: "Payroll_Period",
                column: "Attendance_Period_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Payroll_Period_Company_ID_Payroll_Period_Code_Payroll_Period_Version_Number",
                schema: "Payroll",
                table: "Payroll_Period",
                columns: new[] { "Company_ID", "Payroll_Period_Code", "Payroll_Period_Version_Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Payroll_Period_Company_ID_Salary_Policy_ID",
                schema: "Payroll",
                table: "Payroll_Period",
                columns: new[] { "Company_ID", "Salary_Policy_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Salary_Policy_Company_ID_Salary_Policy_Code_Salary_Policy_Version_Number",
                schema: "Payroll",
                table: "Salary_Policy",
                columns: new[] { "Company_ID", "Salary_Policy_Code", "Salary_Policy_Version_Number" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Payment_Batch",
                schema: "Payroll");

            migrationBuilder.DropTable(
                name: "Payroll_Adjustment",
                schema: "Payroll");

            migrationBuilder.DropTable(
                name: "Payroll_Line",
                schema: "Payroll");

            migrationBuilder.DropTable(
                name: "Payroll_Period",
                schema: "Payroll");

            migrationBuilder.DropTable(
                name: "Salary_Policy",
                schema: "Payroll");
        }
    }
}
