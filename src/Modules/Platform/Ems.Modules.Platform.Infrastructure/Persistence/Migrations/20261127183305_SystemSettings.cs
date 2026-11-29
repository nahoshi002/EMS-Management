using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SystemSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "System_Setting",
                schema: "Platform",
                columns: table => new
                {
                    System_Setting_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    System_Setting_Key = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    System_Setting_Value = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    System_Setting_Is_Secret = table.Column<bool>(type: "bit", nullable: false),
                    System_Setting_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    System_Setting_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    System_Setting_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    System_Setting_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    System_Setting_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_System_Setting", x => x.System_Setting_ID);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "System_Setting",
                schema: "Platform");
        }
    }
}
