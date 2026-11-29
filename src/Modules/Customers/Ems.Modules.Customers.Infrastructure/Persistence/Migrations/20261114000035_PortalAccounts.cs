using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Customers.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PortalAccounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Contact_Portal_Account",
                schema: "Customer",
                columns: table => new
                {
                    Contact_Portal_Account_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Contact_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Contact_Portal_Account_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Contact_Portal_Account_Note = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Contact_Portal_Account_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Contact_Portal_Account_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Contact_Portal_Account_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Contact_Portal_Account_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Contact_Portal_Account_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Contact_Portal_Account", x => x.Contact_Portal_Account_ID);
                    table.ForeignKey(
                        name: "FK_Contact_Portal_Account_Contact_Company_ID_Contact_ID",
                        columns: x => new { x.Company_ID, x.Contact_ID },
                        principalSchema: "Customer",
                        principalTable: "Contact",
                        principalColumns: new[] { "Company_ID", "Contact_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Contact_Portal_Account_Company_ID_Contact_ID",
                schema: "Customer",
                table: "Contact_Portal_Account",
                columns: new[] { "Company_ID", "Contact_ID" },
                unique: true,
                filter: "[Contact_Portal_Account_Status] = N'Active'");

            migrationBuilder.CreateIndex(
                name: "IX_Contact_Portal_Account_Company_ID_User_ID",
                schema: "Customer",
                table: "Contact_Portal_Account",
                columns: new[] { "Company_ID", "User_ID" },
                unique: true,
                filter: "[Contact_Portal_Account_Status] = N'Active'");

            migrationBuilder.CreateIndex(
                name: "IX_Contact_Portal_Account_User_ID",
                schema: "Customer",
                table: "Contact_Portal_Account",
                column: "User_ID");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Contact_Portal_Account",
                schema: "Customer");
        }
    }
}
