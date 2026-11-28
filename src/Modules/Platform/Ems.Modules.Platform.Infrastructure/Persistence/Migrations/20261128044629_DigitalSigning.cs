using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DigitalSigning : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Signing_Request",
                schema: "Platform",
                columns: table => new
                {
                    Signing_Request_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Signing_Request_Source_Type = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Signing_Request_Source_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Signing_Request_File_Name = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Signing_Request_Input_File_Key = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Signing_Request_Output_File_Key = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Signing_Request_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Signing_Request_Display_Code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Signing_Request_Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Signing_Request_Signer_Protected = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Signing_Request_Signer_Name = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    Signing_Request_Certificate_Serial = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Signing_Request_Provider_Transaction_ID = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Signing_Request_Error = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Signing_Request_Expires_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Signing_Request_Completed_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Signing_Request_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Signing_Request_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Signing_Request_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Signing_Request_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Signing_Request_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Signing_Request", x => x.Signing_Request_ID);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Signing_Request_Signing_Request_Source_Type_Signing_Request_Source_ID",
                schema: "Platform",
                table: "Signing_Request",
                columns: new[] { "Signing_Request_Source_Type", "Signing_Request_Source_ID" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Signing_Request",
                schema: "Platform");
        }
    }
}
