using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.HumanResource.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EmployeePhotos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Employee_Photo",
                schema: "Human_Resource",
                columns: table => new
                {
                    Employee_Photo_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_Photo_Storage_Key = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Employee_Photo_Content_Type = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Employee_Photo_Size_Bytes = table.Column<int>(type: "int", nullable: false),
                    Employee_Photo_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Employee_Photo_Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Employee_Photo_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Employee_Photo_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Employee_Photo_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Employee_Photo_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Employee_Photo_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Employee_Photo", x => x.Employee_Photo_ID);
                    table.ForeignKey(
                        name: "FK_Employee_Photo_Employee_Company_ID_Employee_ID",
                        columns: x => new { x.Company_ID, x.Employee_ID },
                        principalSchema: "Human_Resource",
                        principalTable: "Employee",
                        principalColumns: new[] { "Company_ID", "Employee_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Employee_Photo_Company_ID_Employee_ID",
                schema: "Human_Resource",
                table: "Employee_Photo",
                columns: new[] { "Company_ID", "Employee_ID" },
                unique: true,
                filter: "[Employee_Photo_Status] = N'Active'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Employee_Photo",
                schema: "Human_Resource");
        }
    }
}
