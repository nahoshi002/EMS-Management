using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Communication.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MobileDevices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Mobile_Device",
                schema: "Communication",
                columns: table => new
                {
                    Mobile_Device_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Mobile_Device_Push_Token = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Mobile_Device_Platform = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Mobile_Device_Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Mobile_Device_Last_Seen_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Mobile_Device_Notified_Until = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Mobile_Device_Last_Error = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Mobile_Device_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Mobile_Device_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Mobile_Device_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Mobile_Device_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Mobile_Device_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Mobile_Device_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Mobile_Device", x => x.Mobile_Device_ID);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Mobile_Device_Company_ID_Mobile_Device_Push_Token",
                schema: "Communication",
                table: "Mobile_Device",
                columns: new[] { "Company_ID", "Mobile_Device_Push_Token" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Mobile_Device_Company_ID_Mobile_Device_Status_User_ID",
                schema: "Communication",
                table: "Mobile_Device",
                columns: new[] { "Company_ID", "Mobile_Device_Status", "User_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Mobile_Device_User_ID",
                schema: "Communication",
                table: "Mobile_Device",
                column: "User_ID");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Mobile_Device",
                schema: "Communication");
        }
    }
}
