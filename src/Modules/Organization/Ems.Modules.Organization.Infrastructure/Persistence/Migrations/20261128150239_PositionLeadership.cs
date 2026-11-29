using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Organization.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PositionLeadership : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Position_Leadership",
                schema: "Organization",
                columns: table => new
                {
                    Position_Leadership_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Position_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Position_Leadership_Role = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    Position_Leadership_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Position_Leadership_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Position_Leadership_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Position_Leadership_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Position_Leadership_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Position_Leadership", x => x.Position_Leadership_ID);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Position_Leadership_Position_ID",
                schema: "Organization",
                table: "Position_Leadership",
                column: "Position_ID",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Position_Leadership",
                schema: "Organization");
        }
    }
}
