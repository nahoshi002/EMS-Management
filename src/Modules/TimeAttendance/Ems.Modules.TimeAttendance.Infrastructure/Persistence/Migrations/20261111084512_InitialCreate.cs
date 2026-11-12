using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.TimeAttendance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "Attendance");

            migrationBuilder.CreateTable(
                name: "Attendance_Period",
                schema: "Attendance",
                columns: table => new
                {
                    Attendance_Period_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Attendance_Period_Code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Attendance_Period_Start_Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Attendance_Period_End_Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Attendance_Period_Version_Number = table.Column<int>(type: "int", nullable: false),
                    Attendance_Period_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Attendance_Period_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Attendance_Period_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Attendance_Period_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Attendance_Period_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Attendance_Period_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Attendance_Period", x => x.Attendance_Period_ID);
                    table.UniqueConstraint("AK_Attendance_Period_Company_ID_Attendance_Period_ID", x => new { x.Company_ID, x.Attendance_Period_ID });
                });

            migrationBuilder.CreateTable(
                name: "Attendance_Raw",
                schema: "Attendance",
                columns: table => new
                {
                    Attendance_Raw_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Attendance_Raw_Source = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Attendance_Raw_Source_Event_ID = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Attendance_Raw_Occurred_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Attendance_Raw_Payload_Hash = table.Column<string>(type: "char(64)", unicode: false, fixedLength: true, maxLength: 64, nullable: true),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Attendance_Raw_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Attendance_Raw_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Attendance_Raw", x => x.Attendance_Raw_ID);
                });

            migrationBuilder.CreateTable(
                name: "Leave_Request",
                schema: "Attendance",
                columns: table => new
                {
                    Leave_Request_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Leave_Request_Type = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Leave_Request_Start_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Leave_Request_End_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Leave_Request_Reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Leave_Request_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Leave_Request_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Leave_Request_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Leave_Request_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Leave_Request_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Leave_Request_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Leave_Request", x => x.Leave_Request_ID);
                });

            migrationBuilder.CreateTable(
                name: "Work_Shift",
                schema: "Attendance",
                columns: table => new
                {
                    Work_Shift_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Work_Shift_Code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Work_Shift_Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Work_Shift_Start_Time = table.Column<TimeOnly>(type: "time(0)", precision: 0, nullable: false),
                    Work_Shift_End_Time = table.Column<TimeOnly>(type: "time(0)", precision: 0, nullable: false),
                    Work_Shift_Crosses_Midnight = table.Column<bool>(type: "bit", nullable: false),
                    Work_Shift_Break_Minutes = table.Column<int>(type: "int", nullable: false),
                    Work_Shift_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Work_Shift_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Work_Shift_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Work_Shift_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Work_Shift_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Work_Shift", x => x.Work_Shift_ID);
                    table.UniqueConstraint("AK_Work_Shift_Company_ID_Work_Shift_ID", x => new { x.Company_ID, x.Work_Shift_ID });
                });

            migrationBuilder.CreateTable(
                name: "Shift_Assignment",
                schema: "Attendance",
                columns: table => new
                {
                    Shift_Assignment_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Work_Shift_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Shift_Assignment_Work_Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Shift_Assignment_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Shift_Assignment_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Shift_Assignment_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Shift_Assignment_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Shift_Assignment_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Shift_Assignment_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Shift_Assignment", x => x.Shift_Assignment_ID);
                    table.UniqueConstraint("AK_Shift_Assignment_Company_ID_Shift_Assignment_ID", x => new { x.Company_ID, x.Shift_Assignment_ID });
                    table.ForeignKey(
                        name: "FK_Shift_Assignment_Work_Shift_Company_ID_Work_Shift_ID",
                        columns: x => new { x.Company_ID, x.Work_Shift_ID },
                        principalSchema: "Attendance",
                        principalTable: "Work_Shift",
                        principalColumns: new[] { "Company_ID", "Work_Shift_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Attendance",
                schema: "Attendance",
                columns: table => new
                {
                    Attendance_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Shift_Assignment_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Attendance_Period_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Attendance_Work_Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Attendance_Worked_Minutes = table.Column<int>(type: "int", nullable: false),
                    Attendance_Approved_Overtime_Minutes = table.Column<int>(type: "int", nullable: false),
                    Attendance_Rule_Version = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Attendance_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Attendance_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Attendance_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Attendance_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Attendance_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Attendance_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Attendance", x => x.Attendance_ID);
                    table.UniqueConstraint("AK_Attendance_Company_ID_Attendance_ID", x => new { x.Company_ID, x.Attendance_ID });
                    table.ForeignKey(
                        name: "FK_Attendance_Attendance_Period_Company_ID_Attendance_Period_ID",
                        columns: x => new { x.Company_ID, x.Attendance_Period_ID },
                        principalSchema: "Attendance",
                        principalTable: "Attendance_Period",
                        principalColumns: new[] { "Company_ID", "Attendance_Period_ID" });
                    table.ForeignKey(
                        name: "FK_Attendance_Shift_Assignment_Company_ID_Shift_Assignment_ID",
                        columns: x => new { x.Company_ID, x.Shift_Assignment_ID },
                        principalSchema: "Attendance",
                        principalTable: "Shift_Assignment",
                        principalColumns: new[] { "Company_ID", "Shift_Assignment_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Attendance_Adjustment",
                schema: "Attendance",
                columns: table => new
                {
                    Attendance_Adjustment_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Attendance_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Attendance_Adjustment_Reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Attendance_Adjustment_Proposed_Value = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Attendance_Adjustment_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Attendance_Adjustment_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Attendance_Adjustment_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Attendance_Adjustment_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Attendance_Adjustment_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Attendance_Adjustment_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Attendance_Adjustment", x => x.Attendance_Adjustment_ID);
                    table.ForeignKey(
                        name: "FK_Attendance_Adjustment_Attendance_Company_ID_Attendance_ID",
                        columns: x => new { x.Company_ID, x.Attendance_ID },
                        principalSchema: "Attendance",
                        principalTable: "Attendance",
                        principalColumns: new[] { "Company_ID", "Attendance_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Attendance_Company_ID_Attendance_Period_ID_Employee_ID_Attendance_Work_Date",
                schema: "Attendance",
                table: "Attendance",
                columns: new[] { "Company_ID", "Attendance_Period_ID", "Employee_ID", "Attendance_Work_Date" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Attendance_Company_ID_Shift_Assignment_ID",
                schema: "Attendance",
                table: "Attendance",
                columns: new[] { "Company_ID", "Shift_Assignment_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Attendance_Employee_ID",
                schema: "Attendance",
                table: "Attendance",
                column: "Employee_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Attendance_Adjustment_Company_ID_Attendance_ID",
                schema: "Attendance",
                table: "Attendance_Adjustment",
                columns: new[] { "Company_ID", "Attendance_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Attendance_Period_Company_ID_Attendance_Period_Code_Attendance_Period_Version_Number",
                schema: "Attendance",
                table: "Attendance_Period",
                columns: new[] { "Company_ID", "Attendance_Period_Code", "Attendance_Period_Version_Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Attendance_Raw_Company_ID_Attendance_Raw_Source_Attendance_Raw_Source_Event_ID",
                schema: "Attendance",
                table: "Attendance_Raw",
                columns: new[] { "Company_ID", "Attendance_Raw_Source", "Attendance_Raw_Source_Event_ID" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Attendance_Raw_Company_ID_Employee_ID_Attendance_Raw_Occurred_At",
                schema: "Attendance",
                table: "Attendance_Raw",
                columns: new[] { "Company_ID", "Employee_ID", "Attendance_Raw_Occurred_At" });

            migrationBuilder.CreateIndex(
                name: "IX_Attendance_Raw_Employee_ID",
                schema: "Attendance",
                table: "Attendance_Raw",
                column: "Employee_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Leave_Request_Company_ID_Employee_ID_Leave_Request_Start_At",
                schema: "Attendance",
                table: "Leave_Request",
                columns: new[] { "Company_ID", "Employee_ID", "Leave_Request_Start_At" });

            migrationBuilder.CreateIndex(
                name: "IX_Leave_Request_Employee_ID",
                schema: "Attendance",
                table: "Leave_Request",
                column: "Employee_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Shift_Assignment_Company_ID_Employee_ID_Shift_Assignment_Work_Date",
                schema: "Attendance",
                table: "Shift_Assignment",
                columns: new[] { "Company_ID", "Employee_ID", "Shift_Assignment_Work_Date" },
                unique: true,
                filter: "[Shift_Assignment_Status] = N'Planned'");

            migrationBuilder.CreateIndex(
                name: "IX_Shift_Assignment_Company_ID_Work_Shift_ID",
                schema: "Attendance",
                table: "Shift_Assignment",
                columns: new[] { "Company_ID", "Work_Shift_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Shift_Assignment_Employee_ID",
                schema: "Attendance",
                table: "Shift_Assignment",
                column: "Employee_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Work_Shift_Company_ID_Work_Shift_Code",
                schema: "Attendance",
                table: "Work_Shift",
                columns: new[] { "Company_ID", "Work_Shift_Code" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Attendance_Adjustment",
                schema: "Attendance");

            migrationBuilder.DropTable(
                name: "Attendance_Raw",
                schema: "Attendance");

            migrationBuilder.DropTable(
                name: "Leave_Request",
                schema: "Attendance");

            migrationBuilder.DropTable(
                name: "Attendance",
                schema: "Attendance");

            migrationBuilder.DropTable(
                name: "Attendance_Period",
                schema: "Attendance");

            migrationBuilder.DropTable(
                name: "Shift_Assignment",
                schema: "Attendance");

            migrationBuilder.DropTable(
                name: "Work_Shift",
                schema: "Attendance");
        }
    }
}
