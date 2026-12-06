using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.HumanResource.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class IdentityCheck : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_Employee_Change_Request_Company_ID_Employee_Change_Request_ID",
                schema: "Human_Resource",
                table: "Employee_Change_Request",
                columns: new[] { "Company_ID", "Employee_Change_Request_ID" });

            migrationBuilder.CreateTable(
                name: "Employee_Identity_Check",
                schema: "Human_Resource",
                columns: table => new
                {
                    Employee_Identity_Check_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_Change_Request_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_Identity_Check_Source = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Employee_Identity_Check_Qr_Raw = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    Employee_Identity_Check_Number = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    Employee_Identity_Check_Old_Number = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    Employee_Identity_Check_Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Employee_Identity_Check_Birth_Date = table.Column<DateOnly>(type: "date", nullable: true),
                    Employee_Identity_Check_Sex = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    Employee_Identity_Check_Address = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Employee_Identity_Check_Issue_Date = table.Column<DateOnly>(type: "date", nullable: true),
                    Employee_Identity_Check_Front_Key = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                    Employee_Identity_Check_Back_Key = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                    Employee_Identity_Check_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Employee_Identity_Check_Verified_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Employee_Identity_Check_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Employee_Identity_Check_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Employee_Identity_Check_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Employee_Identity_Check_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Employee_Identity_Check_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Employee_Identity_Check", x => x.Employee_Identity_Check_ID);
                    table.ForeignKey(
                        name: "FK_Employee_Identity_Check_Employee_Change_Request_Company_ID_Employee_Change_Request_ID",
                        columns: x => new { x.Company_ID, x.Employee_Change_Request_ID },
                        principalSchema: "Human_Resource",
                        principalTable: "Employee_Change_Request",
                        principalColumns: new[] { "Company_ID", "Employee_Change_Request_ID" });
                    table.ForeignKey(
                        name: "FK_Employee_Identity_Check_Employee_Company_ID_Employee_ID",
                        columns: x => new { x.Company_ID, x.Employee_ID },
                        principalSchema: "Human_Resource",
                        principalTable: "Employee",
                        principalColumns: new[] { "Company_ID", "Employee_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Employee_Identity_Check_Company_ID_Employee_Change_Request_ID",
                schema: "Human_Resource",
                table: "Employee_Identity_Check",
                columns: new[] { "Company_ID", "Employee_Change_Request_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Employee_Identity_Check_Company_ID_Employee_ID_Employee_Identity_Check_Status",
                schema: "Human_Resource",
                table: "Employee_Identity_Check",
                columns: new[] { "Company_ID", "Employee_ID", "Employee_Identity_Check_Status" });

            migrationBuilder.CreateIndex(
                name: "IX_Employee_Identity_Check_Employee_Change_Request_ID",
                schema: "Human_Resource",
                table: "Employee_Identity_Check",
                column: "Employee_Change_Request_ID",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Employee_Identity_Check",
                schema: "Human_Resource");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Employee_Change_Request_Company_ID_Employee_Change_Request_ID",
                schema: "Human_Resource",
                table: "Employee_Change_Request");
        }
    }
}
