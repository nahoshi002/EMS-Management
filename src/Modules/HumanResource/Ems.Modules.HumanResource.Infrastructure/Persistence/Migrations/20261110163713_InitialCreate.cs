using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.HumanResource.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "Human_Resource");

            migrationBuilder.CreateTable(
                name: "Employee",
                schema: "Human_Resource",
                columns: table => new
                {
                    Employee_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_Code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Employee_Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Employee_Birth_Date = table.Column<DateOnly>(type: "date", nullable: true),
                    Employee_Email = table.Column<string>(type: "nvarchar(320)", maxLength: 320, nullable: true),
                    Employee_Phone = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    Employee_Identity_Number = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Employee_Hire_Date = table.Column<DateOnly>(type: "date", nullable: true),
                    Employee_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Employee_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Employee_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Employee_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Employee_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Employee_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Employee", x => x.Employee_ID);
                    table.UniqueConstraint("AK_Employee_Company_ID_Employee_ID", x => new { x.Company_ID, x.Employee_ID });
                });

            migrationBuilder.CreateTable(
                name: "Employee_Assignment",
                schema: "Human_Resource",
                columns: table => new
                {
                    Employee_Assignment_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Position_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Department_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_Assignment_Is_Primary = table.Column<bool>(type: "bit", nullable: false),
                    Employee_Assignment_Effective_From = table.Column<DateOnly>(type: "date", nullable: false),
                    Employee_Assignment_Effective_To = table.Column<DateOnly>(type: "date", nullable: true),
                    Employee_Assignment_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Employee_Assignment_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Employee_Assignment_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Employee_Assignment_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Employee_Assignment_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Employee_Assignment", x => x.Employee_Assignment_ID);
                    table.ForeignKey(
                        name: "FK_Employee_Assignment_Employee_Company_ID_Employee_ID",
                        columns: x => new { x.Company_ID, x.Employee_ID },
                        principalSchema: "Human_Resource",
                        principalTable: "Employee",
                        principalColumns: new[] { "Company_ID", "Employee_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Employee_Company_ID_Employee_Code",
                schema: "Human_Resource",
                table: "Employee",
                columns: new[] { "Company_ID", "Employee_Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Employee_Assignment_Company_ID_Employee_ID",
                schema: "Human_Resource",
                table: "Employee_Assignment",
                columns: new[] { "Company_ID", "Employee_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Employee_Assignment_Department_ID",
                schema: "Human_Resource",
                table: "Employee_Assignment",
                column: "Department_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Employee_Assignment_Employee_ID_Employee_Assignment_Effective_From",
                schema: "Human_Resource",
                table: "Employee_Assignment",
                columns: new[] { "Employee_ID", "Employee_Assignment_Effective_From" });

            migrationBuilder.CreateIndex(
                name: "IX_Employee_Assignment_Position_ID",
                schema: "Human_Resource",
                table: "Employee_Assignment",
                column: "Position_ID");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Employee_Assignment",
                schema: "Human_Resource");

            migrationBuilder.DropTable(
                name: "Employee",
                schema: "Human_Resource");
        }
    }
}
