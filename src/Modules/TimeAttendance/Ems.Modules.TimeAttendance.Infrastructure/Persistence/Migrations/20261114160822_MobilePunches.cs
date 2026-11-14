using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.TimeAttendance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MobilePunches : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_Attendance_Raw_Company_ID_Attendance_Raw_ID",
                schema: "Attendance",
                table: "Attendance_Raw",
                columns: new[] { "Company_ID", "Attendance_Raw_ID" });

            migrationBuilder.CreateTable(
                name: "Attendance_Geofence",
                schema: "Attendance",
                columns: table => new
                {
                    Attendance_Geofence_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Attendance_Geofence_Code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Attendance_Geofence_Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Attendance_Geofence_Latitude = table.Column<decimal>(type: "decimal(9,6)", precision: 9, scale: 6, nullable: false),
                    Attendance_Geofence_Longitude = table.Column<decimal>(type: "decimal(9,6)", precision: 9, scale: 6, nullable: false),
                    Attendance_Geofence_Radius_Meters = table.Column<int>(type: "int", nullable: false),
                    Department_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Attendance_Geofence_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Attendance_Geofence_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Attendance_Geofence_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Attendance_Geofence_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Attendance_Geofence_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Attendance_Geofence_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Attendance_Geofence", x => x.Attendance_Geofence_ID);
                    table.UniqueConstraint("AK_Attendance_Geofence_Company_ID_Attendance_Geofence_ID", x => new { x.Company_ID, x.Attendance_Geofence_ID });
                });

            migrationBuilder.CreateTable(
                name: "Mobile_Punch",
                schema: "Attendance",
                columns: table => new
                {
                    Mobile_Punch_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Mobile_Punch_Client_Event_ID = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Mobile_Punch_Occurred_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Mobile_Punch_Client_Time = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Mobile_Punch_Latitude = table.Column<decimal>(type: "decimal(9,6)", precision: 9, scale: 6, nullable: true),
                    Mobile_Punch_Longitude = table.Column<decimal>(type: "decimal(9,6)", precision: 9, scale: 6, nullable: true),
                    Mobile_Punch_Accuracy_Meters = table.Column<int>(type: "int", nullable: true),
                    Mobile_Punch_Is_Mocked = table.Column<bool>(type: "bit", nullable: false),
                    Attendance_Geofence_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Mobile_Punch_Distance_Meters = table.Column<int>(type: "int", nullable: true),
                    Mobile_Punch_Review_Reason = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Mobile_Punch_Device_Info = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Mobile_Punch_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Reviewed_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Mobile_Punch_Reviewed_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Mobile_Punch_Review_Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Attendance_Raw_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Mobile_Punch_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Mobile_Punch_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Mobile_Punch_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Mobile_Punch_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Mobile_Punch_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Mobile_Punch", x => x.Mobile_Punch_ID);
                    table.ForeignKey(
                        name: "FK_Mobile_Punch_Attendance_Geofence_Company_ID_Attendance_Geofence_ID",
                        columns: x => new { x.Company_ID, x.Attendance_Geofence_ID },
                        principalSchema: "Attendance",
                        principalTable: "Attendance_Geofence",
                        principalColumns: new[] { "Company_ID", "Attendance_Geofence_ID" });
                    table.ForeignKey(
                        name: "FK_Mobile_Punch_Attendance_Raw_Company_ID_Attendance_Raw_ID",
                        columns: x => new { x.Company_ID, x.Attendance_Raw_ID },
                        principalSchema: "Attendance",
                        principalTable: "Attendance_Raw",
                        principalColumns: new[] { "Company_ID", "Attendance_Raw_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Attendance_Geofence_Company_ID_Attendance_Geofence_Code",
                schema: "Attendance",
                table: "Attendance_Geofence",
                columns: new[] { "Company_ID", "Attendance_Geofence_Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Attendance_Geofence_Department_ID",
                schema: "Attendance",
                table: "Attendance_Geofence",
                column: "Department_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Mobile_Punch_Company_ID_Attendance_Geofence_ID",
                schema: "Attendance",
                table: "Mobile_Punch",
                columns: new[] { "Company_ID", "Attendance_Geofence_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Mobile_Punch_Company_ID_Attendance_Raw_ID",
                schema: "Attendance",
                table: "Mobile_Punch",
                columns: new[] { "Company_ID", "Attendance_Raw_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Mobile_Punch_Company_ID_Employee_ID_Mobile_Punch_Occurred_At",
                schema: "Attendance",
                table: "Mobile_Punch",
                columns: new[] { "Company_ID", "Employee_ID", "Mobile_Punch_Occurred_At" });

            migrationBuilder.CreateIndex(
                name: "IX_Mobile_Punch_Company_ID_Mobile_Punch_Client_Event_ID",
                schema: "Attendance",
                table: "Mobile_Punch",
                columns: new[] { "Company_ID", "Mobile_Punch_Client_Event_ID" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Mobile_Punch_Company_ID_Mobile_Punch_Status_Mobile_Punch_Occurred_At",
                schema: "Attendance",
                table: "Mobile_Punch",
                columns: new[] { "Company_ID", "Mobile_Punch_Status", "Mobile_Punch_Occurred_At" });

            migrationBuilder.CreateIndex(
                name: "IX_Mobile_Punch_Employee_ID",
                schema: "Attendance",
                table: "Mobile_Punch",
                column: "Employee_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Mobile_Punch_Reviewed_By_User_ID",
                schema: "Attendance",
                table: "Mobile_Punch",
                column: "Reviewed_By_User_ID");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Mobile_Punch",
                schema: "Attendance");

            migrationBuilder.DropTable(
                name: "Attendance_Geofence",
                schema: "Attendance");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Attendance_Raw_Company_ID_Attendance_Raw_ID",
                schema: "Attendance",
                table: "Attendance_Raw");
        }
    }
}
