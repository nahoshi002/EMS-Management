using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.TimeAttendance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TimeClockPull : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Time_Clock_Device_Comm_Key",
                schema: "Attendance",
                table: "Time_Clock_Device",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Time_Clock_Device_Connection_Mode",
                schema: "Attendance",
                table: "Time_Clock_Device",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                // Máy khai báo trước 2026-11-23 đều là máy tự đẩy (ADMS); máy mới mặc định kết nối qua IP do ứng dụng đặt.
                defaultValue: "Push");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "Time_Clock_Device_Last_Sync_At",
                schema: "Attendance",
                table: "Time_Clock_Device",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Time_Clock_Device_Last_Sync_Error",
                schema: "Attendance",
                table: "Time_Clock_Device",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Time_Clock_Device_Network_Address",
                schema: "Attendance",
                table: "Time_Clock_Device",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Time_Clock_Device_Port",
                schema: "Attendance",
                table: "Time_Clock_Device",
                type: "int",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Time_Clock_Device_Comm_Key",
                schema: "Attendance",
                table: "Time_Clock_Device");

            migrationBuilder.DropColumn(
                name: "Time_Clock_Device_Connection_Mode",
                schema: "Attendance",
                table: "Time_Clock_Device");

            migrationBuilder.DropColumn(
                name: "Time_Clock_Device_Last_Sync_At",
                schema: "Attendance",
                table: "Time_Clock_Device");

            migrationBuilder.DropColumn(
                name: "Time_Clock_Device_Last_Sync_Error",
                schema: "Attendance",
                table: "Time_Clock_Device");

            migrationBuilder.DropColumn(
                name: "Time_Clock_Device_Network_Address",
                schema: "Attendance",
                table: "Time_Clock_Device");

            migrationBuilder.DropColumn(
                name: "Time_Clock_Device_Port",
                schema: "Attendance",
                table: "Time_Clock_Device");
        }
    }
}
