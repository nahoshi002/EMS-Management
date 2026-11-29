using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Cases.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CaseAttachments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Case_Attachment",
                schema: "Service",
                columns: table => new
                {
                    Case_Attachment_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Case_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Document_Version_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Case_Attachment_File_Name = table.Column<string>(type: "nvarchar(260)", maxLength: 260, nullable: false),
                    Case_Attachment_Visibility = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Case_Attachment_Origin = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Case_Attachment_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Case_Attachment_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Case_Attachment_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Case_Attachment_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Case_Attachment_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Case_Attachment", x => x.Case_Attachment_ID);
                    table.ForeignKey(
                        name: "FK_Case_Attachment_Case_Company_ID_Case_ID",
                        columns: x => new { x.Company_ID, x.Case_ID },
                        principalSchema: "Service",
                        principalTable: "Case",
                        principalColumns: new[] { "Company_ID", "Case_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Case_Attachment_Company_ID_Case_ID",
                schema: "Service",
                table: "Case_Attachment",
                columns: new[] { "Company_ID", "Case_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Case_Attachment_Document_Version_ID",
                schema: "Service",
                table: "Case_Attachment",
                column: "Document_Version_ID");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Case_Attachment",
                schema: "Service");
        }
    }
}
