using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.HumanResource.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EmployeeChangeRequest : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Employee_Change_Request",
                schema: "Human_Resource",
                columns: table => new
                {
                    Employee_Change_Request_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_Change_Request_Changes = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Employee_Change_Request_Reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Evidence_Document_Version_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Employee_Change_Request_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Employee_Change_Request_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Employee_Change_Request_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Employee_Change_Request_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Employee_Change_Request_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Employee_Change_Request_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Employee_Change_Request", x => x.Employee_Change_Request_ID);
                    table.ForeignKey(
                        name: "FK_Employee_Change_Request_Employee_Company_ID_Employee_ID",
                        columns: x => new { x.Company_ID, x.Employee_ID },
                        principalSchema: "Human_Resource",
                        principalTable: "Employee",
                        principalColumns: new[] { "Company_ID", "Employee_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Employee_Change_Request_Company_ID_Employee_ID",
                schema: "Human_Resource",
                table: "Employee_Change_Request",
                columns: new[] { "Company_ID", "Employee_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Employee_Change_Request_Evidence_Document_Version_ID",
                schema: "Human_Resource",
                table: "Employee_Change_Request",
                column: "Evidence_Document_Version_ID");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Employee_Change_Request",
                schema: "Human_Resource");
        }
    }
}
