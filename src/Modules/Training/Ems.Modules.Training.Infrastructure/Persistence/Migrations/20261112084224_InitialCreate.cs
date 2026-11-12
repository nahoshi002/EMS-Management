using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Training.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "Training");

            migrationBuilder.CreateTable(
                name: "Training_Course",
                schema: "Training",
                columns: table => new
                {
                    Training_Course_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Training_Course_Code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Training_Course_Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Training_Course_Start_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Training_Course_End_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Training_Course_Budget_Amount = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: true),
                    Training_Course_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Training_Course_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Training_Course_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Training_Course_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Training_Course_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Training_Course_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Training_Course", x => x.Training_Course_ID);
                    table.UniqueConstraint("AK_Training_Course_Company_ID_Training_Course_ID", x => new { x.Company_ID, x.Training_Course_ID });
                });

            migrationBuilder.CreateTable(
                name: "Training_Course_Detail",
                schema: "Training",
                columns: table => new
                {
                    Training_Course_Detail_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Training_Course_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Credential_Type_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Training_Course_Detail_Instructor = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    Training_Course_Detail_Location = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    Training_Course_Detail_Currency_Code = table.Column<string>(type: "char(3)", unicode: false, fixedLength: true, maxLength: 3, nullable: true),
                    Training_Course_Detail_Actual_Cost = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: true),
                    Training_Course_Detail_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Training_Course_Detail_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Training_Course_Detail_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Training_Course_Detail_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Training_Course_Detail_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Training_Course_Detail", x => x.Training_Course_Detail_ID);
                    table.ForeignKey(
                        name: "FK_Training_Course_Detail_Training_Course_Company_ID_Training_Course_ID",
                        columns: x => new { x.Company_ID, x.Training_Course_ID },
                        principalSchema: "Training",
                        principalTable: "Training_Course",
                        principalColumns: new[] { "Company_ID", "Training_Course_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Training_Enrollment",
                schema: "Training",
                columns: table => new
                {
                    Training_Enrollment_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Training_Course_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Training_Enrollment_Attendance_Result = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Training_Enrollment_Completion_Result = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Training_Enrollment_Assessment_Result = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Employee_Credential_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Training_Enrollment_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Training_Enrollment_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Training_Enrollment_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Training_Enrollment_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Training_Enrollment_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Training_Enrollment", x => x.Training_Enrollment_ID);
                    table.UniqueConstraint("AK_Training_Enrollment_Company_ID_Training_Enrollment_ID", x => new { x.Company_ID, x.Training_Enrollment_ID });
                    table.ForeignKey(
                        name: "FK_Training_Enrollment_Training_Course_Company_ID_Training_Course_ID",
                        columns: x => new { x.Company_ID, x.Training_Course_ID },
                        principalSchema: "Training",
                        principalTable: "Training_Course",
                        principalColumns: new[] { "Company_ID", "Training_Course_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Training_Need",
                schema: "Training",
                columns: table => new
                {
                    Training_Need_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Position_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Credential_Type_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Training_Course_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Training_Need_Objective = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Training_Need_Reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Training_Need_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Training_Need_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Training_Need_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Training_Need_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Training_Need_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Training_Need_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Training_Need", x => x.Training_Need_ID);
                    table.ForeignKey(
                        name: "FK_Training_Need_Training_Course_Company_ID_Training_Course_ID",
                        columns: x => new { x.Company_ID, x.Training_Course_ID },
                        principalSchema: "Training",
                        principalTable: "Training_Course",
                        principalColumns: new[] { "Company_ID", "Training_Course_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Training_Enrollment_State",
                schema: "Training",
                columns: table => new
                {
                    Training_Enrollment_State_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Training_Enrollment_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Training_Enrollment_State_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Training_Enrollment_State_Approved_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Training_Enrollment_State_Reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Training_Enrollment_State_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Training_Enrollment_State_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Training_Enrollment_State_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Training_Enrollment_State_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Training_Enrollment_State_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Training_Enrollment_State", x => x.Training_Enrollment_State_ID);
                    table.ForeignKey(
                        name: "FK_Training_Enrollment_State_Training_Enrollment_Company_ID_Training_Enrollment_ID",
                        columns: x => new { x.Company_ID, x.Training_Enrollment_ID },
                        principalSchema: "Training",
                        principalTable: "Training_Enrollment",
                        principalColumns: new[] { "Company_ID", "Training_Enrollment_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Training_Course_Company_ID_Training_Course_Code",
                schema: "Training",
                table: "Training_Course",
                columns: new[] { "Company_ID", "Training_Course_Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Training_Course_Detail_Company_ID_Training_Course_ID",
                schema: "Training",
                table: "Training_Course_Detail",
                columns: new[] { "Company_ID", "Training_Course_ID" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Training_Course_Detail_Credential_Type_ID",
                schema: "Training",
                table: "Training_Course_Detail",
                column: "Credential_Type_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Training_Enrollment_Company_ID_Training_Course_ID",
                schema: "Training",
                table: "Training_Enrollment",
                columns: new[] { "Company_ID", "Training_Course_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Training_Enrollment_Employee_Credential_ID",
                schema: "Training",
                table: "Training_Enrollment",
                column: "Employee_Credential_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Training_Enrollment_Employee_ID",
                schema: "Training",
                table: "Training_Enrollment",
                column: "Employee_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Training_Enrollment_Employee_ID_Training_Course_ID",
                schema: "Training",
                table: "Training_Enrollment",
                columns: new[] { "Employee_ID", "Training_Course_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Training_Enrollment_State_Company_ID_Training_Enrollment_ID",
                schema: "Training",
                table: "Training_Enrollment_State",
                columns: new[] { "Company_ID", "Training_Enrollment_ID" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Training_Need_Company_ID_Training_Course_ID",
                schema: "Training",
                table: "Training_Need",
                columns: new[] { "Company_ID", "Training_Course_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Training_Need_Credential_Type_ID",
                schema: "Training",
                table: "Training_Need",
                column: "Credential_Type_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Training_Need_Employee_ID",
                schema: "Training",
                table: "Training_Need",
                column: "Employee_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Training_Need_Position_ID",
                schema: "Training",
                table: "Training_Need",
                column: "Position_ID");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Training_Course_Detail",
                schema: "Training");

            migrationBuilder.DropTable(
                name: "Training_Enrollment_State",
                schema: "Training");

            migrationBuilder.DropTable(
                name: "Training_Need",
                schema: "Training");

            migrationBuilder.DropTable(
                name: "Training_Enrollment",
                schema: "Training");

            migrationBuilder.DropTable(
                name: "Training_Course",
                schema: "Training");
        }
    }
}
