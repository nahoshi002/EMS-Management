using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.TimeAttendance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TimeClocks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Time_Clock_Device",
                schema: "Attendance",
                columns: table => new
                {
                    Time_Clock_Device_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Time_Clock_Device_Serial_Number = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Time_Clock_Device_Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Department_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Time_Clock_Device_Time_Zone_Offset_Minutes = table.Column<int>(type: "int", nullable: false),
                    Time_Clock_Device_Allowed_Address = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Time_Clock_Device_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Time_Clock_Device_Last_Seen_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Time_Clock_Device_Last_Address = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    Time_Clock_Device_Info = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Time_Clock_Device_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Time_Clock_Device_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Time_Clock_Device_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Time_Clock_Device_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Time_Clock_Device_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Time_Clock_Device", x => x.Time_Clock_Device_ID);
                    table.UniqueConstraint("AK_Time_Clock_Device_Company_ID_Time_Clock_Device_ID", x => new { x.Company_ID, x.Time_Clock_Device_ID });
                });

            migrationBuilder.CreateTable(
                name: "Time_Clock_Enrollment",
                schema: "Attendance",
                columns: table => new
                {
                    Time_Clock_Enrollment_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Time_Clock_Enrollment_PIN = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Time_Clock_Enrollment_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Time_Clock_Enrollment_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Time_Clock_Enrollment_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Time_Clock_Enrollment_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Time_Clock_Enrollment_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Time_Clock_Enrollment_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Time_Clock_Enrollment", x => x.Time_Clock_Enrollment_ID);
                });

            migrationBuilder.CreateTable(
                name: "Time_Clock_Batch",
                schema: "Attendance",
                columns: table => new
                {
                    Time_Clock_Batch_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Time_Clock_Device_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Time_Clock_Batch_Received_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Time_Clock_Batch_Payload = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Time_Clock_Batch_Line_Count = table.Column<int>(type: "int", nullable: false),
                    Time_Clock_Batch_Created_Count = table.Column<int>(type: "int", nullable: false),
                    Time_Clock_Batch_Duplicate_Count = table.Column<int>(type: "int", nullable: false),
                    Time_Clock_Batch_Error_Count = table.Column<int>(type: "int", nullable: false),
                    Time_Clock_Batch_Error_Detail = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Time_Clock_Batch_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Time_Clock_Batch_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Time_Clock_Batch_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Time_Clock_Batch_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Time_Clock_Batch_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Time_Clock_Batch", x => x.Time_Clock_Batch_ID);
                    table.ForeignKey(
                        name: "FK_Time_Clock_Batch_Time_Clock_Device_Company_ID_Time_Clock_Device_ID",
                        columns: x => new { x.Company_ID, x.Time_Clock_Device_ID },
                        principalSchema: "Attendance",
                        principalTable: "Time_Clock_Device",
                        principalColumns: new[] { "Company_ID", "Time_Clock_Device_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Time_Clock_Batch_Company_ID_Time_Clock_Device_ID_Time_Clock_Batch_Received_At",
                schema: "Attendance",
                table: "Time_Clock_Batch",
                columns: new[] { "Company_ID", "Time_Clock_Device_ID", "Time_Clock_Batch_Received_At" });

            migrationBuilder.CreateIndex(
                name: "IX_Time_Clock_Device_Department_ID",
                schema: "Attendance",
                table: "Time_Clock_Device",
                column: "Department_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Time_Clock_Device_Time_Clock_Device_Serial_Number",
                schema: "Attendance",
                table: "Time_Clock_Device",
                column: "Time_Clock_Device_Serial_Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Time_Clock_Enrollment_Company_ID_Employee_ID",
                schema: "Attendance",
                table: "Time_Clock_Enrollment",
                columns: new[] { "Company_ID", "Employee_ID" },
                unique: true,
                filter: "[Time_Clock_Enrollment_Status] = N'Active'");

            migrationBuilder.CreateIndex(
                name: "IX_Time_Clock_Enrollment_Company_ID_Time_Clock_Enrollment_PIN",
                schema: "Attendance",
                table: "Time_Clock_Enrollment",
                columns: new[] { "Company_ID", "Time_Clock_Enrollment_PIN" },
                unique: true,
                filter: "[Time_Clock_Enrollment_Status] = N'Active'");

            migrationBuilder.CreateIndex(
                name: "IX_Time_Clock_Enrollment_Employee_ID",
                schema: "Attendance",
                table: "Time_Clock_Enrollment",
                column: "Employee_ID");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Time_Clock_Batch",
                schema: "Attendance");

            migrationBuilder.DropTable(
                name: "Time_Clock_Enrollment",
                schema: "Attendance");

            migrationBuilder.DropTable(
                name: "Time_Clock_Device",
                schema: "Attendance");
        }
    }
}
