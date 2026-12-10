using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Documents.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DocumentNumberingIssuer : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Document_Detail_Company_ID_Document_Type_ID_Document_Detail_Direction_Document_Detail_Book_Year_Document_Detail_Sequence",
                schema: "Document",
                table: "Document_Detail");

            migrationBuilder.AddColumn<string>(
                name: "Document_Type_Issuer_Mode",
                schema: "Document",
                table: "Document_Type",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "Company"); // TN-12 sửa 2026-12-10: loại hiện có do bệnh viện ban hành

            migrationBuilder.AddColumn<Guid>(
                name: "Issuer_Department_ID",
                schema: "Document",
                table: "Document_Type",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "Issuer_Department_ID",
                schema: "Document",
                table: "Document_Detail",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Document_Type_Issuer_Department_ID",
                schema: "Document",
                table: "Document_Type",
                column: "Issuer_Department_ID");

            // Số thứ tự cấp theo quy tắc cũ (sổ loại × hướng, cùng ngày 2026-12-10, chưa triển khai) không thuộc sổ đơn vị ban hành mới: bỏ số thứ tự,
            // giữ nguyên số văn bản đã cấp – tránh trùng khi tạo chỉ mục duy nhất của sổ mới.
            migrationBuilder.Sql("UPDATE [Document].[Document_Detail] SET [Document_Detail_Sequence] = NULL WHERE [Document_Detail_Sequence] IS NOT NULL;");

            migrationBuilder.CreateIndex(
                name: "IX_Document_Detail_Company_ID_Issuer_Department_ID_Document_Detail_Book_Year_Document_Detail_Sequence",
                schema: "Document",
                table: "Document_Detail",
                columns: new[] { "Company_ID", "Issuer_Department_ID", "Document_Detail_Book_Year", "Document_Detail_Sequence" },
                unique: true,
                filter: "[Document_Detail_Sequence] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Document_Detail_Issuer_Department_ID",
                schema: "Document",
                table: "Document_Detail",
                column: "Issuer_Department_ID");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Document_Type_Issuer_Department_ID",
                schema: "Document",
                table: "Document_Type");

            migrationBuilder.DropIndex(
                name: "IX_Document_Detail_Company_ID_Issuer_Department_ID_Document_Detail_Book_Year_Document_Detail_Sequence",
                schema: "Document",
                table: "Document_Detail");

            migrationBuilder.DropIndex(
                name: "IX_Document_Detail_Issuer_Department_ID",
                schema: "Document",
                table: "Document_Detail");

            migrationBuilder.DropColumn(
                name: "Document_Type_Issuer_Mode",
                schema: "Document",
                table: "Document_Type");

            migrationBuilder.DropColumn(
                name: "Issuer_Department_ID",
                schema: "Document",
                table: "Document_Type");

            migrationBuilder.DropColumn(
                name: "Issuer_Department_ID",
                schema: "Document",
                table: "Document_Detail");

            migrationBuilder.CreateIndex(
                name: "IX_Document_Detail_Company_ID_Document_Type_ID_Document_Detail_Direction_Document_Detail_Book_Year_Document_Detail_Sequence",
                schema: "Document",
                table: "Document_Detail",
                columns: new[] { "Company_ID", "Document_Type_ID", "Document_Detail_Direction", "Document_Detail_Book_Year", "Document_Detail_Sequence" },
                filter: "[Document_Detail_Sequence] IS NOT NULL");
        }
    }
}
