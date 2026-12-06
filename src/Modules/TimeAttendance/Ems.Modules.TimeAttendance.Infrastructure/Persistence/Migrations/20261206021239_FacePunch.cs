using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.TimeAttendance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FacePunch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_Mobile_Punch_Company_ID_Mobile_Punch_ID",
                schema: "Attendance",
                table: "Mobile_Punch",
                columns: new[] { "Company_ID", "Mobile_Punch_ID" });

            migrationBuilder.CreateTable(
                name: "Biometric_Consent",
                schema: "Attendance",
                columns: table => new
                {
                    Biometric_Consent_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Biometric_Consent_Action = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Biometric_Consent_Text_Version = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Biometric_Consent_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Biometric_Consent_Device_Info = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Biometric_Consent_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Biometric_Consent_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Biometric_Consent_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Biometric_Consent_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Biometric_Consent_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Biometric_Consent", x => x.Biometric_Consent_ID);
                });

            migrationBuilder.CreateTable(
                name: "Employee_Face_Profile",
                schema: "Attendance",
                columns: table => new
                {
                    Employee_Face_Profile_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_Face_Profile_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Employee_Face_Profile_Embedding = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Employee_Face_Profile_Photo_Key = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                    Employee_Face_Profile_Quality = table.Column<decimal>(type: "decimal(5,4)", precision: 5, scale: 4, nullable: false),
                    Decided_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Employee_Face_Profile_Decided_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Employee_Face_Profile_Decision_Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Employee_Face_Profile_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Employee_Face_Profile_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Employee_Face_Profile_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Employee_Face_Profile_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Employee_Face_Profile_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Employee_Face_Profile", x => x.Employee_Face_Profile_ID);
                });

            migrationBuilder.CreateTable(
                name: "Face_Challenge",
                schema: "Attendance",
                columns: table => new
                {
                    Face_Challenge_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Face_Challenge_Nonce = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Face_Challenge_Purpose = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Face_Challenge_Direction = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    Face_Challenge_Expires_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Face_Challenge_Used_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Face_Challenge_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Face_Challenge_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Face_Challenge_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Face_Challenge_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Face_Challenge_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Face_Challenge", x => x.Face_Challenge_ID);
                });

            migrationBuilder.CreateTable(
                name: "Mobile_Punch_Face",
                schema: "Attendance",
                columns: table => new
                {
                    Mobile_Punch_Face_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Mobile_Punch_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Mobile_Punch_Face_Result = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Mobile_Punch_Face_Score = table.Column<decimal>(type: "decimal(5,4)", precision: 5, scale: 4, nullable: true),
                    Mobile_Punch_Face_Selfie_Key = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: true),
                    Mobile_Punch_Face_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Mobile_Punch_Face_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Mobile_Punch_Face_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Mobile_Punch_Face_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Mobile_Punch_Face_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Mobile_Punch_Face", x => x.Mobile_Punch_Face_ID);
                    table.ForeignKey(
                        name: "FK_Mobile_Punch_Face_Mobile_Punch_Company_ID_Mobile_Punch_ID",
                        columns: x => new { x.Company_ID, x.Mobile_Punch_ID },
                        principalSchema: "Attendance",
                        principalTable: "Mobile_Punch",
                        principalColumns: new[] { "Company_ID", "Mobile_Punch_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Biometric_Consent_Company_ID_Employee_ID_Biometric_Consent_At",
                schema: "Attendance",
                table: "Biometric_Consent",
                columns: new[] { "Company_ID", "Employee_ID", "Biometric_Consent_At" });

            migrationBuilder.CreateIndex(
                name: "IX_Biometric_Consent_Employee_ID",
                schema: "Attendance",
                table: "Biometric_Consent",
                column: "Employee_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Employee_Face_Profile_Company_ID_Employee_ID_Employee_Face_Profile_Status",
                schema: "Attendance",
                table: "Employee_Face_Profile",
                columns: new[] { "Company_ID", "Employee_ID", "Employee_Face_Profile_Status" });

            migrationBuilder.CreateIndex(
                name: "IX_Employee_Face_Profile_Decided_By_User_ID",
                schema: "Attendance",
                table: "Employee_Face_Profile",
                column: "Decided_By_User_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Employee_Face_Profile_Employee_ID",
                schema: "Attendance",
                table: "Employee_Face_Profile",
                column: "Employee_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Face_Challenge_Employee_ID",
                schema: "Attendance",
                table: "Face_Challenge",
                column: "Employee_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Face_Challenge_Face_Challenge_Nonce",
                schema: "Attendance",
                table: "Face_Challenge",
                column: "Face_Challenge_Nonce",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Mobile_Punch_Face_Company_ID_Mobile_Punch_ID",
                schema: "Attendance",
                table: "Mobile_Punch_Face",
                columns: new[] { "Company_ID", "Mobile_Punch_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Mobile_Punch_Face_Mobile_Punch_ID",
                schema: "Attendance",
                table: "Mobile_Punch_Face",
                column: "Mobile_Punch_ID",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Biometric_Consent",
                schema: "Attendance");

            migrationBuilder.DropTable(
                name: "Employee_Face_Profile",
                schema: "Attendance");

            migrationBuilder.DropTable(
                name: "Face_Challenge",
                schema: "Attendance");

            migrationBuilder.DropTable(
                name: "Mobile_Punch_Face",
                schema: "Attendance");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Mobile_Punch_Company_ID_Mobile_Punch_ID",
                schema: "Attendance",
                table: "Mobile_Punch");
        }
    }
}
