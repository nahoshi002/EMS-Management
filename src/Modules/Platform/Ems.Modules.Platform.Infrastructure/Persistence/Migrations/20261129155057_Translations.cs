using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Translations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Translation",
                schema: "Platform",
                columns: table => new
                {
                    Translation_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Translation_Language = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    Translation_Key = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                    Translation_Value = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Translation_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Translation_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Translation_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Translation_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Translation_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Translation", x => x.Translation_ID);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Translation_Company_ID_Translation_Language_Translation_Key",
                schema: "Platform",
                table: "Translation",
                columns: new[] { "Company_ID", "Translation_Language", "Translation_Key" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Translation",
                schema: "Platform");
        }
    }
}
