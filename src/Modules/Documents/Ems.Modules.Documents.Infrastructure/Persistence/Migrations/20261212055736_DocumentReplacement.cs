using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Documents.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DocumentReplacement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "Replaces_Document_ID",
                schema: "Document",
                table: "Document_Detail",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Document_Detail_Company_ID_Replaces_Document_ID",
                schema: "Document",
                table: "Document_Detail",
                columns: new[] { "Company_ID", "Replaces_Document_ID" });

            migrationBuilder.AddForeignKey(
                name: "FK_Document_Detail_Document_Company_ID_Replaces_Document_ID",
                schema: "Document",
                table: "Document_Detail",
                columns: new[] { "Company_ID", "Replaces_Document_ID" },
                principalSchema: "Document",
                principalTable: "Document",
                principalColumns: new[] { "Company_ID", "Document_ID" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Document_Detail_Document_Company_ID_Replaces_Document_ID",
                schema: "Document",
                table: "Document_Detail");

            migrationBuilder.DropIndex(
                name: "IX_Document_Detail_Company_ID_Replaces_Document_ID",
                schema: "Document",
                table: "Document_Detail");

            migrationBuilder.DropColumn(
                name: "Replaces_Document_ID",
                schema: "Document",
                table: "Document_Detail");
        }
    }
}
