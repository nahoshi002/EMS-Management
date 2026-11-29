using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Communication.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ZaloOaConnection : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Zalo_OA_Connection",
                schema: "Communication",
                columns: table => new
                {
                    Zalo_OA_Connection_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Zalo_OA_Connection_OA_ID = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Zalo_OA_Connection_Access_Token = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Zalo_OA_Connection_Access_Token_Expires_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Zalo_OA_Connection_Refresh_Token = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Zalo_OA_Connection_Refresh_Token_Expires_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Zalo_OA_Connection_Last_Refreshed_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Zalo_OA_Connection_Last_Error = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Zalo_OA_Connection_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Zalo_OA_Connection_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Zalo_OA_Connection_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Zalo_OA_Connection_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Zalo_OA_Connection_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Zalo_OA_Connection_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Zalo_OA_Connection", x => x.Zalo_OA_Connection_ID);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Zalo_OA_Connection_Company_ID",
                schema: "Communication",
                table: "Zalo_OA_Connection",
                column: "Company_ID",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Zalo_OA_Connection",
                schema: "Communication");
        }
    }
}
