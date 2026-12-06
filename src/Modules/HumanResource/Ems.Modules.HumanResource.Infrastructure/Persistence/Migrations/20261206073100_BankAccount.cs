using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.HumanResource.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BankAccount : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Employee_Bank_Account",
                schema: "Human_Resource",
                columns: table => new
                {
                    Employee_Bank_Account_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_Change_Request_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_Bank_Account_Bank_Code = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Employee_Bank_Account_Number = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Employee_Bank_Account_Holder_Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Employee_Bank_Account_Name_Matches = table.Column<bool>(type: "bit", nullable: false),
                    Employee_Bank_Account_Name_Check = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Employee_Bank_Account_Bank_Holder_Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Employee_Bank_Account_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Employee_Bank_Account_Activated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Employee_Bank_Account_Deactivated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Employee_Bank_Account_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Employee_Bank_Account_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Employee_Bank_Account_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Employee_Bank_Account_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Employee_Bank_Account_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Employee_Bank_Account", x => x.Employee_Bank_Account_ID);
                    table.ForeignKey(
                        name: "FK_Employee_Bank_Account_Employee_Change_Request_Company_ID_Employee_Change_Request_ID",
                        columns: x => new { x.Company_ID, x.Employee_Change_Request_ID },
                        principalSchema: "Human_Resource",
                        principalTable: "Employee_Change_Request",
                        principalColumns: new[] { "Company_ID", "Employee_Change_Request_ID" });
                    table.ForeignKey(
                        name: "FK_Employee_Bank_Account_Employee_Company_ID_Employee_ID",
                        columns: x => new { x.Company_ID, x.Employee_ID },
                        principalSchema: "Human_Resource",
                        principalTable: "Employee",
                        principalColumns: new[] { "Company_ID", "Employee_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Employee_Bank_Account_Company_ID_Employee_Change_Request_ID",
                schema: "Human_Resource",
                table: "Employee_Bank_Account",
                columns: new[] { "Company_ID", "Employee_Change_Request_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Employee_Bank_Account_Company_ID_Employee_ID_Employee_Bank_Account_Status",
                schema: "Human_Resource",
                table: "Employee_Bank_Account",
                columns: new[] { "Company_ID", "Employee_ID", "Employee_Bank_Account_Status" });

            migrationBuilder.CreateIndex(
                name: "IX_Employee_Bank_Account_Employee_Change_Request_ID",
                schema: "Human_Resource",
                table: "Employee_Bank_Account",
                column: "Employee_Change_Request_ID",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Employee_Bank_Account",
                schema: "Human_Resource");
        }
    }
}
