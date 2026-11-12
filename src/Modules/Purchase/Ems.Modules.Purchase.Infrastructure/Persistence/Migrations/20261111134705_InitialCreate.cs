using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Purchase.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "Purchase");

            migrationBuilder.CreateTable(
                name: "Partner",
                schema: "Purchase",
                columns: table => new
                {
                    Partner_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Partner_Code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Partner_Name = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Partner_Type = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Partner_Tax_Number = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Partner_Email = table.Column<string>(type: "nvarchar(320)", maxLength: 320, nullable: true),
                    Partner_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Partner_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Partner_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Partner_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Partner_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Partner_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Partner", x => x.Partner_ID);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Partner_Company_ID_Partner_Code",
                schema: "Purchase",
                table: "Partner",
                columns: new[] { "Company_ID", "Partner_Code" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Partner",
                schema: "Purchase");
        }
    }
}
