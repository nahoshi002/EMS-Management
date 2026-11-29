using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.TimeAttendance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PerformanceIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Leave_Request_Company_ID_Leave_Request_Status_Leave_Request_Start_At",
                schema: "Attendance",
                table: "Leave_Request",
                columns: new[] { "Company_ID", "Leave_Request_Status", "Leave_Request_Start_At" })
                .Annotation("SqlServer:Include", new[] { "Leave_Request_End_At", "Employee_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Attendance_Company_ID_Attendance_Work_Date",
                schema: "Attendance",
                table: "Attendance",
                columns: new[] { "Company_ID", "Attendance_Work_Date" })
                .Annotation("SqlServer:Include", new[] { "Attendance_Status", "Employee_ID" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Leave_Request_Company_ID_Leave_Request_Status_Leave_Request_Start_At",
                schema: "Attendance",
                table: "Leave_Request");

            migrationBuilder.DropIndex(
                name: "IX_Attendance_Company_ID_Attendance_Work_Date",
                schema: "Attendance",
                table: "Attendance");
        }
    }
}
