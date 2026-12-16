using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Documents.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DocumentNumberingAttachments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Document_Type_Approval_Mode",
                schema: "Document",
                table: "Document_Type",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "Inherit"); // TN-12: loại cũ theo cấu hình duyệt chung như trước

            migrationBuilder.AddColumn<string>(
                name: "Document_Type_Number_Mode",
                schema: "Document",
                table: "Document_Type",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "Manual"); // TN-12: loại cũ giữ số nhập tay như trước

            migrationBuilder.AddColumn<string>(
                name: "Document_Type_Number_Pattern",
                schema: "Document",
                table: "Document_Type",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Document_Detail_Attachment_Context",
                schema: "Document",
                table: "Document_Detail",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Document_Detail_Sequence",
                schema: "Document",
                table: "Document_Detail",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Document_Attachment_Profile",
                schema: "Document",
                columns: table => new
                {
                    Document_Attachment_Profile_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Document_Attachment_Profile_Context = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Document_Type_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Document_Attachment_Profile_Direction = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Document_Attachment_Profile_Name_Template = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Document_Attachment_Profile_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Document_Attachment_Profile_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Document_Attachment_Profile_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Document_Attachment_Profile_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Document_Attachment_Profile_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Document_Attachment_Profile_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Document_Attachment_Profile", x => x.Document_Attachment_Profile_ID);
                    table.ForeignKey(
                        name: "FK_Document_Attachment_Profile_Document_Type_Company_ID_Document_Type_ID",
                        columns: x => new { x.Company_ID, x.Document_Type_ID },
                        principalSchema: "Document",
                        principalTable: "Document_Type",
                        principalColumns: new[] { "Company_ID", "Document_Type_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Document_Detail_Company_ID_Document_Type_ID_Document_Detail_Direction_Document_Detail_Book_Year_Document_Detail_Sequence",
                schema: "Document",
                table: "Document_Detail",
                columns: new[] { "Company_ID", "Document_Type_ID", "Document_Detail_Direction", "Document_Detail_Book_Year", "Document_Detail_Sequence" },
                filter: "[Document_Detail_Sequence] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Document_Attachment_Profile_Company_ID_Document_Attachment_Profile_Context",
                schema: "Document",
                table: "Document_Attachment_Profile",
                columns: new[] { "Company_ID", "Document_Attachment_Profile_Context" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Document_Attachment_Profile_Company_ID_Document_Type_ID",
                schema: "Document",
                table: "Document_Attachment_Profile",
                columns: new[] { "Company_ID", "Document_Type_ID" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Document_Attachment_Profile",
                schema: "Document");

            migrationBuilder.DropIndex(
                name: "IX_Document_Detail_Company_ID_Document_Type_ID_Document_Detail_Direction_Document_Detail_Book_Year_Document_Detail_Sequence",
                schema: "Document",
                table: "Document_Detail");

            migrationBuilder.DropColumn(
                name: "Document_Type_Approval_Mode",
                schema: "Document",
                table: "Document_Type");

            migrationBuilder.DropColumn(
                name: "Document_Type_Number_Mode",
                schema: "Document",
                table: "Document_Type");

            migrationBuilder.DropColumn(
                name: "Document_Type_Number_Pattern",
                schema: "Document",
                table: "Document_Type");

            migrationBuilder.DropColumn(
                name: "Document_Detail_Attachment_Context",
                schema: "Document",
                table: "Document_Detail");

            migrationBuilder.DropColumn(
                name: "Document_Detail_Sequence",
                schema: "Document",
                table: "Document_Detail");
        }
    }
}
