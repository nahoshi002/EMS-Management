using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Security.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UserPreferences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "User_Preference",
                schema: "Security",
                columns: table => new
                {
                    User_Preference_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    User_Preference_Language = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    User_Preference_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    User_Preference_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    User_Preference_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    User_Preference_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    User_Preference_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_User_Preference", x => x.User_Preference_ID);
                    table.ForeignKey(
                        name: "FK_User_Preference_User_Company_ID_User_ID",
                        columns: x => new { x.Company_ID, x.User_ID },
                        principalSchema: "Security",
                        principalTable: "User",
                        principalColumns: new[] { "Company_ID", "User_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_User_Preference_Company_ID_User_ID",
                schema: "Security",
                table: "User_Preference",
                columns: new[] { "Company_ID", "User_ID" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_User_Preference_User_ID",
                schema: "Security",
                table: "User_Preference",
                column: "User_ID");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "User_Preference",
                schema: "Security");
        }
    }
}
