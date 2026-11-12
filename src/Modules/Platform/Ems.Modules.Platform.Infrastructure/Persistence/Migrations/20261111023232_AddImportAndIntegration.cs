using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddImportAndIntegration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Import_Batch",
                schema: "Platform",
                columns: table => new
                {
                    Import_Batch_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Import_Batch_Type = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Import_Batch_Source_Hash = table.Column<string>(type: "char(64)", unicode: false, fixedLength: true, maxLength: 64, nullable: false),
                    Import_Batch_Rows_Total = table.Column<int>(type: "int", nullable: false),
                    Import_Batch_Rows_Accepted = table.Column<int>(type: "int", nullable: false),
                    Import_Batch_Error_File_Key = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Import_Batch_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Import_Batch_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Import_Batch_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Import_Batch_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Import_Batch_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Import_Batch_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Import_Batch", x => x.Import_Batch_ID);
                });

            migrationBuilder.CreateTable(
                name: "Integration_Message",
                schema: "Platform",
                columns: table => new
                {
                    Integration_Message_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Integration_Message_System_Code = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Integration_Message_External_Event_ID = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Integration_Message_Direction = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Integration_Message_Payload_Hash = table.Column<string>(type: "char(64)", unicode: false, fixedLength: true, maxLength: 64, nullable: false),
                    Integration_Message_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Integration_Message_Retry_Count = table.Column<int>(type: "int", nullable: false),
                    Integration_Message_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Integration_Message_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Integration_Message_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Integration_Message_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Integration_Message_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Integration_Message", x => x.Integration_Message_ID);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Import_Batch_Company_ID_Import_Batch_Type_Import_Batch_Source_Hash",
                schema: "Platform",
                table: "Import_Batch",
                columns: new[] { "Company_ID", "Import_Batch_Type", "Import_Batch_Source_Hash" });

            migrationBuilder.CreateIndex(
                name: "IX_Integration_Message_Integration_Message_Status_Integration_Message_System_Code",
                schema: "Platform",
                table: "Integration_Message",
                columns: new[] { "Integration_Message_Status", "Integration_Message_System_Code" });

            migrationBuilder.CreateIndex(
                name: "UX_Integration_Message_System_Event",
                schema: "Platform",
                table: "Integration_Message",
                columns: new[] { "Company_ID", "Integration_Message_System_Code", "Integration_Message_External_Event_ID" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Import_Batch",
                schema: "Platform");

            migrationBuilder.DropTable(
                name: "Integration_Message",
                schema: "Platform");
        }
    }
}
