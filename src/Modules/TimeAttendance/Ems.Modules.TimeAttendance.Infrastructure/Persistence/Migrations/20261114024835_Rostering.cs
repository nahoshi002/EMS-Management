using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.TimeAttendance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Rostering : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Roster",
                schema: "Attendance",
                columns: table => new
                {
                    Roster_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Department_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Roster_Start_Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Roster_End_Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Roster_Version_Number = table.Column<int>(type: "int", nullable: false),
                    Roster_Note = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Roster_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Roster_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Roster_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Roster_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Roster_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Roster_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Roster", x => x.Roster_ID);
                    table.UniqueConstraint("AK_Roster_Company_ID_Roster_ID", x => new { x.Company_ID, x.Roster_ID });
                });

            migrationBuilder.CreateTable(
                name: "Rotation_Pattern",
                schema: "Attendance",
                columns: table => new
                {
                    Rotation_Pattern_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Rotation_Pattern_Code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Rotation_Pattern_Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Rotation_Pattern_Definition = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Rotation_Pattern_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Rotation_Pattern_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Rotation_Pattern_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Rotation_Pattern_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Rotation_Pattern_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Rotation_Pattern_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Rotation_Pattern", x => x.Rotation_Pattern_ID);
                });

            migrationBuilder.CreateTable(
                name: "Shift_Swap_Request",
                schema: "Attendance",
                columns: table => new
                {
                    Shift_Swap_Request_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Shift_Swap_Request_Type = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Requester_Employee_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Shift_Assignment_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Counterpart_Employee_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Counterpart_Assignment_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Shift_Swap_Request_Reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Shift_Swap_Request_Responded_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Shift_Swap_Request_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Shift_Swap_Request_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Shift_Swap_Request_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Shift_Swap_Request_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Shift_Swap_Request_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Shift_Swap_Request_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Shift_Swap_Request", x => x.Shift_Swap_Request_ID);
                    table.ForeignKey(
                        name: "FK_Shift_Swap_Request_Shift_Assignment_Company_ID_Counterpart_Assignment_ID",
                        columns: x => new { x.Company_ID, x.Counterpart_Assignment_ID },
                        principalSchema: "Attendance",
                        principalTable: "Shift_Assignment",
                        principalColumns: new[] { "Company_ID", "Shift_Assignment_ID" });
                    table.ForeignKey(
                        name: "FK_Shift_Swap_Request_Shift_Assignment_Company_ID_Shift_Assignment_ID",
                        columns: x => new { x.Company_ID, x.Shift_Assignment_ID },
                        principalSchema: "Attendance",
                        principalTable: "Shift_Assignment",
                        principalColumns: new[] { "Company_ID", "Shift_Assignment_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Staffing_Requirement",
                schema: "Attendance",
                columns: table => new
                {
                    Staffing_Requirement_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Department_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Work_Shift_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Position_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Staffing_Requirement_Min_Count = table.Column<int>(type: "int", nullable: false),
                    Staffing_Requirement_Days_Of_Week = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Staffing_Requirement_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Staffing_Requirement_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Staffing_Requirement_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Staffing_Requirement_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Staffing_Requirement_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Staffing_Requirement_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Staffing_Requirement", x => x.Staffing_Requirement_ID);
                    table.ForeignKey(
                        name: "FK_Staffing_Requirement_Work_Shift_Company_ID_Work_Shift_ID",
                        columns: x => new { x.Company_ID, x.Work_Shift_ID },
                        principalSchema: "Attendance",
                        principalTable: "Work_Shift",
                        principalColumns: new[] { "Company_ID", "Work_Shift_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Work_Shift_Setting",
                schema: "Attendance",
                columns: table => new
                {
                    Work_Shift_Setting_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Work_Shift_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Work_Shift_Setting_Kind = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Work_Shift_Setting_Is_Night = table.Column<bool>(type: "bit", nullable: false),
                    Work_Shift_Setting_Rest_After_Minutes = table.Column<int>(type: "int", nullable: false),
                    Work_Shift_Setting_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Work_Shift_Setting_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Work_Shift_Setting_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Work_Shift_Setting_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Work_Shift_Setting_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Work_Shift_Setting", x => x.Work_Shift_Setting_ID);
                    table.ForeignKey(
                        name: "FK_Work_Shift_Setting_Work_Shift_Company_ID_Work_Shift_ID",
                        columns: x => new { x.Company_ID, x.Work_Shift_ID },
                        principalSchema: "Attendance",
                        principalTable: "Work_Shift",
                        principalColumns: new[] { "Company_ID", "Work_Shift_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Roster_Entry",
                schema: "Attendance",
                columns: table => new
                {
                    Roster_Entry_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Roster_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Roster_Entry_Work_Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Work_Shift_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Roster_Entry_Source = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Shift_Assignment_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Roster_Entry_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Roster_Entry_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Roster_Entry_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Roster_Entry_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Roster_Entry_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Roster_Entry_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Roster_Entry", x => x.Roster_Entry_ID);
                    table.ForeignKey(
                        name: "FK_Roster_Entry_Roster_Company_ID_Roster_ID",
                        columns: x => new { x.Company_ID, x.Roster_ID },
                        principalSchema: "Attendance",
                        principalTable: "Roster",
                        principalColumns: new[] { "Company_ID", "Roster_ID" });
                    table.ForeignKey(
                        name: "FK_Roster_Entry_Shift_Assignment_Company_ID_Shift_Assignment_ID",
                        columns: x => new { x.Company_ID, x.Shift_Assignment_ID },
                        principalSchema: "Attendance",
                        principalTable: "Shift_Assignment",
                        principalColumns: new[] { "Company_ID", "Shift_Assignment_ID" });
                    table.ForeignKey(
                        name: "FK_Roster_Entry_Work_Shift_Company_ID_Work_Shift_ID",
                        columns: x => new { x.Company_ID, x.Work_Shift_ID },
                        principalSchema: "Attendance",
                        principalTable: "Work_Shift",
                        principalColumns: new[] { "Company_ID", "Work_Shift_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Roster_Company_ID_Department_ID_Roster_Start_Date_Roster_Version_Number",
                schema: "Attendance",
                table: "Roster",
                columns: new[] { "Company_ID", "Department_ID", "Roster_Start_Date", "Roster_Version_Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Roster_Department_ID",
                schema: "Attendance",
                table: "Roster",
                column: "Department_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Roster_Entry_Company_ID_Roster_ID_Employee_ID_Roster_Entry_Work_Date",
                schema: "Attendance",
                table: "Roster_Entry",
                columns: new[] { "Company_ID", "Roster_ID", "Employee_ID", "Roster_Entry_Work_Date" },
                unique: true,
                filter: "[Roster_Entry_Status] = N'Active'");

            migrationBuilder.CreateIndex(
                name: "IX_Roster_Entry_Company_ID_Shift_Assignment_ID",
                schema: "Attendance",
                table: "Roster_Entry",
                columns: new[] { "Company_ID", "Shift_Assignment_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Roster_Entry_Company_ID_Work_Shift_ID",
                schema: "Attendance",
                table: "Roster_Entry",
                columns: new[] { "Company_ID", "Work_Shift_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Roster_Entry_Employee_ID",
                schema: "Attendance",
                table: "Roster_Entry",
                column: "Employee_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Rotation_Pattern_Company_ID_Rotation_Pattern_Code",
                schema: "Attendance",
                table: "Rotation_Pattern",
                columns: new[] { "Company_ID", "Rotation_Pattern_Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Shift_Swap_Request_Company_ID_Counterpart_Assignment_ID",
                schema: "Attendance",
                table: "Shift_Swap_Request",
                columns: new[] { "Company_ID", "Counterpart_Assignment_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Shift_Swap_Request_Company_ID_Counterpart_Employee_ID",
                schema: "Attendance",
                table: "Shift_Swap_Request",
                columns: new[] { "Company_ID", "Counterpart_Employee_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Shift_Swap_Request_Company_ID_Requester_Employee_ID",
                schema: "Attendance",
                table: "Shift_Swap_Request",
                columns: new[] { "Company_ID", "Requester_Employee_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Shift_Swap_Request_Company_ID_Shift_Assignment_ID",
                schema: "Attendance",
                table: "Shift_Swap_Request",
                columns: new[] { "Company_ID", "Shift_Assignment_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Shift_Swap_Request_Counterpart_Employee_ID",
                schema: "Attendance",
                table: "Shift_Swap_Request",
                column: "Counterpart_Employee_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Shift_Swap_Request_Requester_Employee_ID",
                schema: "Attendance",
                table: "Shift_Swap_Request",
                column: "Requester_Employee_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Staffing_Requirement_Company_ID_Work_Shift_ID",
                schema: "Attendance",
                table: "Staffing_Requirement",
                columns: new[] { "Company_ID", "Work_Shift_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Staffing_Requirement_Department_ID",
                schema: "Attendance",
                table: "Staffing_Requirement",
                column: "Department_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Staffing_Requirement_Position_ID",
                schema: "Attendance",
                table: "Staffing_Requirement",
                column: "Position_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Work_Shift_Setting_Company_ID_Work_Shift_ID",
                schema: "Attendance",
                table: "Work_Shift_Setting",
                columns: new[] { "Company_ID", "Work_Shift_ID" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Roster_Entry",
                schema: "Attendance");

            migrationBuilder.DropTable(
                name: "Rotation_Pattern",
                schema: "Attendance");

            migrationBuilder.DropTable(
                name: "Shift_Swap_Request",
                schema: "Attendance");

            migrationBuilder.DropTable(
                name: "Staffing_Requirement",
                schema: "Attendance");

            migrationBuilder.DropTable(
                name: "Work_Shift_Setting",
                schema: "Attendance");

            migrationBuilder.DropTable(
                name: "Roster",
                schema: "Attendance");
        }
    }
}
