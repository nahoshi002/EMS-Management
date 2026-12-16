using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.TimeAttendance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WorkScheduleExtraShift : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Shift_Assignment_Company_ID_Employee_ID_Shift_Assignment_Work_Date",
                schema: "Attendance",
                table: "Shift_Assignment");

            migrationBuilder.AddUniqueConstraint(
                name: "AK_Rotation_Pattern_Company_ID_Rotation_Pattern_ID",
                schema: "Attendance",
                table: "Rotation_Pattern",
                columns: new[] { "Company_ID", "Rotation_Pattern_ID" });

            migrationBuilder.CreateTable(
                name: "Attendance_Extra_Shift",
                schema: "Attendance",
                columns: table => new
                {
                    Attendance_Extra_Shift_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Attendance_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Attendance_Extra_Shift_Duty_Count = table.Column<int>(type: "int", nullable: false),
                    Attendance_Extra_Shift_Duty_Minutes = table.Column<int>(type: "int", nullable: false),
                    Attendance_Extra_Shift_Overtime_Minutes = table.Column<int>(type: "int", nullable: false),
                    Attendance_Extra_Shift_Overtime_Only = table.Column<bool>(type: "bit", nullable: false),
                    Attendance_Extra_Shift_Codes = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Attendance_Extra_Shift_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Attendance_Extra_Shift_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Attendance_Extra_Shift_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Attendance_Extra_Shift_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Attendance_Extra_Shift_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Attendance_Extra_Shift", x => x.Attendance_Extra_Shift_ID);
                    table.ForeignKey(
                        name: "FK_Attendance_Extra_Shift_Attendance_Company_ID_Attendance_ID",
                        columns: x => new { x.Company_ID, x.Attendance_ID },
                        principalSchema: "Attendance",
                        principalTable: "Attendance",
                        principalColumns: new[] { "Company_ID", "Attendance_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Work_Schedule",
                schema: "Attendance",
                columns: table => new
                {
                    Work_Schedule_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Rotation_Pattern_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Work_Schedule_Effective_From = table.Column<DateOnly>(type: "date", nullable: false),
                    Work_Schedule_Effective_To = table.Column<DateOnly>(type: "date", nullable: true),
                    Work_Schedule_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Work_Schedule_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Work_Schedule_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Work_Schedule_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Work_Schedule_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Work_Schedule_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Work_Schedule", x => x.Work_Schedule_ID);
                    table.ForeignKey(
                        name: "FK_Work_Schedule_Rotation_Pattern_Company_ID_Rotation_Pattern_ID",
                        columns: x => new { x.Company_ID, x.Rotation_Pattern_ID },
                        principalSchema: "Attendance",
                        principalTable: "Rotation_Pattern",
                        principalColumns: new[] { "Company_ID", "Rotation_Pattern_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Shift_Assignment_Company_ID_Employee_ID_Shift_Assignment_Work_Date",
                schema: "Attendance",
                table: "Shift_Assignment",
                columns: new[] { "Company_ID", "Employee_ID", "Shift_Assignment_Work_Date" },
                filter: "[Shift_Assignment_Status] = N'Planned'");

            migrationBuilder.CreateIndex(
                name: "IX_Attendance_Extra_Shift_Attendance_ID",
                schema: "Attendance",
                table: "Attendance_Extra_Shift",
                column: "Attendance_ID",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Attendance_Extra_Shift_Company_ID_Attendance_ID",
                schema: "Attendance",
                table: "Attendance_Extra_Shift",
                columns: new[] { "Company_ID", "Attendance_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Work_Schedule_Company_ID_Employee_ID_Work_Schedule_Effective_From",
                schema: "Attendance",
                table: "Work_Schedule",
                columns: new[] { "Company_ID", "Employee_ID", "Work_Schedule_Effective_From" });

            migrationBuilder.CreateIndex(
                name: "IX_Work_Schedule_Company_ID_Rotation_Pattern_ID",
                schema: "Attendance",
                table: "Work_Schedule",
                columns: new[] { "Company_ID", "Rotation_Pattern_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Work_Schedule_Employee_ID",
                schema: "Attendance",
                table: "Work_Schedule",
                column: "Employee_ID");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Attendance_Extra_Shift",
                schema: "Attendance");

            migrationBuilder.DropTable(
                name: "Work_Schedule",
                schema: "Attendance");

            migrationBuilder.DropIndex(
                name: "IX_Shift_Assignment_Company_ID_Employee_ID_Shift_Assignment_Work_Date",
                schema: "Attendance",
                table: "Shift_Assignment");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Rotation_Pattern_Company_ID_Rotation_Pattern_ID",
                schema: "Attendance",
                table: "Rotation_Pattern");

            migrationBuilder.CreateIndex(
                name: "IX_Shift_Assignment_Company_ID_Employee_ID_Shift_Assignment_Work_Date",
                schema: "Attendance",
                table: "Shift_Assignment",
                columns: new[] { "Company_ID", "Employee_ID", "Shift_Assignment_Work_Date" },
                unique: true,
                filter: "[Shift_Assignment_Status] = N'Planned'");
        }
    }
}
