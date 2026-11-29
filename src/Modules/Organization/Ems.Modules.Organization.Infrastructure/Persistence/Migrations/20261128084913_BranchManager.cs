using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Organization.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BranchManager : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Branch_Manager",
                schema: "Organization",
                columns: table => new
                {
                    Branch_Manager_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Branch_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Branch_Manager_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Branch_Manager_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Branch_Manager_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Branch_Manager_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Branch_Manager_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Branch_Manager", x => x.Branch_Manager_ID);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Branch_Manager_Branch_ID",
                schema: "Organization",
                table: "Branch_Manager",
                column: "Branch_ID",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Branch_Manager_Employee_ID",
                schema: "Organization",
                table: "Branch_Manager",
                column: "Employee_ID");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Branch_Manager",
                schema: "Organization");
        }
    }
}
