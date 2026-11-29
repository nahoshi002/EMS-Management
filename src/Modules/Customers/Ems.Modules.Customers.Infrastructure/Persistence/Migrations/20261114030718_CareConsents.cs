using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Customers.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CareConsents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Contact_Consent",
                schema: "Customer",
                columns: table => new
                {
                    Contact_Consent_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Contact_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Contact_Consent_Channel = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Contact_Consent_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Contact_Consent_Source = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Contact_Consent_Recorded_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Contact_Consent_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Contact_Consent_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Contact_Consent_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Contact_Consent_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Contact_Consent_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Contact_Consent", x => x.Contact_Consent_ID);
                    table.ForeignKey(
                        name: "FK_Contact_Consent_Contact_Company_ID_Contact_ID",
                        columns: x => new { x.Company_ID, x.Contact_ID },
                        principalSchema: "Customer",
                        principalTable: "Contact",
                        principalColumns: new[] { "Company_ID", "Contact_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Contact_Detail",
                schema: "Customer",
                columns: table => new
                {
                    Contact_Detail_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Contact_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Contact_Detail_Birth_Date = table.Column<DateOnly>(type: "date", nullable: true),
                    Contact_Detail_Zalo_User_ID = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Contact_Detail_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Contact_Detail_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Contact_Detail_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Contact_Detail_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Contact_Detail_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Contact_Detail", x => x.Contact_Detail_ID);
                    table.ForeignKey(
                        name: "FK_Contact_Detail_Contact_Company_ID_Contact_ID",
                        columns: x => new { x.Company_ID, x.Contact_ID },
                        principalSchema: "Customer",
                        principalTable: "Contact",
                        principalColumns: new[] { "Company_ID", "Contact_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Contact_Consent_Company_ID_Contact_ID_Contact_Consent_Channel_Contact_Consent_Recorded_At",
                schema: "Customer",
                table: "Contact_Consent",
                columns: new[] { "Company_ID", "Contact_ID", "Contact_Consent_Channel", "Contact_Consent_Recorded_At" });

            migrationBuilder.CreateIndex(
                name: "IX_Contact_Detail_Company_ID_Contact_ID",
                schema: "Customer",
                table: "Contact_Detail",
                columns: new[] { "Company_ID", "Contact_ID" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Contact_Consent",
                schema: "Customer");

            migrationBuilder.DropTable(
                name: "Contact_Detail",
                schema: "Customer");
        }
    }
}
