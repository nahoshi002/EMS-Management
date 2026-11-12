using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Documents.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "Document");

            migrationBuilder.CreateTable(
                name: "Document",
                schema: "Document",
                columns: table => new
                {
                    Document_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Document_Code = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Document_Name = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Document_Type = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Document_Classification = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Document_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Document_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Document_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Document_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Document_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Document_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Document", x => x.Document_ID);
                    table.UniqueConstraint("AK_Document_Company_ID_Document_ID", x => new { x.Company_ID, x.Document_ID });
                });

            migrationBuilder.CreateTable(
                name: "Document_Link",
                schema: "Document",
                columns: table => new
                {
                    Document_Link_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Document_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Document_Link_Source_Type = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Document_Link_Source_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Document_Link_Access_Policy = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Document_Link_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Document_Link_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Document_Link_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Document_Link_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Document_Link_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Document_Link", x => x.Document_Link_ID);
                    table.ForeignKey(
                        name: "FK_Document_Link_Document_Company_ID_Document_ID",
                        columns: x => new { x.Company_ID, x.Document_ID },
                        principalSchema: "Document",
                        principalTable: "Document",
                        principalColumns: new[] { "Company_ID", "Document_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Document_Version",
                schema: "Document",
                columns: table => new
                {
                    Document_Version_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Document_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Document_Version_Version_Number = table.Column<int>(type: "int", nullable: false),
                    Document_Version_Storage_Key = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Document_Version_File_Name = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Document_Version_Mime_Type = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Document_Version_Size_Bytes = table.Column<long>(type: "bigint", nullable: false),
                    Document_Version_Checksum = table.Column<string>(type: "char(64)", unicode: false, fixedLength: true, maxLength: 64, nullable: false),
                    Document_Version_Effective_From = table.Column<DateOnly>(type: "date", nullable: true),
                    Document_Version_Effective_To = table.Column<DateOnly>(type: "date", nullable: true),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Document_Version_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Document_Version_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Document_Version", x => x.Document_Version_ID);
                    table.UniqueConstraint("AK_Document_Version_Company_ID_Document_Version_ID", x => new { x.Company_ID, x.Document_Version_ID });
                    table.ForeignKey(
                        name: "FK_Document_Version_Document_Company_ID_Document_ID",
                        columns: x => new { x.Company_ID, x.Document_ID },
                        principalSchema: "Document",
                        principalTable: "Document",
                        principalColumns: new[] { "Company_ID", "Document_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Document_Read",
                schema: "Document",
                columns: table => new
                {
                    Document_Read_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Document_Version_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Document_Read_Read_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Document_Read_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Document_Read_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Document_Read", x => x.Document_Read_ID);
                    table.ForeignKey(
                        name: "FK_Document_Read_Document_Version_Company_ID_Document_Version_ID",
                        columns: x => new { x.Company_ID, x.Document_Version_ID },
                        principalSchema: "Document",
                        principalTable: "Document_Version",
                        principalColumns: new[] { "Company_ID", "Document_Version_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Document_Company_ID_Document_Code",
                schema: "Document",
                table: "Document",
                columns: new[] { "Company_ID", "Document_Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Document_Link_Company_ID_Document_ID",
                schema: "Document",
                table: "Document_Link",
                columns: new[] { "Company_ID", "Document_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Document_Link_Document_Link_Source_Type_Document_Link_Source_ID",
                schema: "Document",
                table: "Document_Link",
                columns: new[] { "Document_Link_Source_Type", "Document_Link_Source_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Document_Read_Company_ID_Document_Version_ID_User_ID",
                schema: "Document",
                table: "Document_Read",
                columns: new[] { "Company_ID", "Document_Version_ID", "User_ID" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Document_Read_User_ID",
                schema: "Document",
                table: "Document_Read",
                column: "User_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Document_Version_Company_ID_Document_ID_Document_Version_Version_Number",
                schema: "Document",
                table: "Document_Version",
                columns: new[] { "Company_ID", "Document_ID", "Document_Version_Version_Number" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Document_Link",
                schema: "Document");

            migrationBuilder.DropTable(
                name: "Document_Read",
                schema: "Document");

            migrationBuilder.DropTable(
                name: "Document_Version",
                schema: "Document");

            migrationBuilder.DropTable(
                name: "Document",
                schema: "Document");
        }
    }
}
