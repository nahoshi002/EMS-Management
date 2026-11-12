using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Security.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDelegation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Delegation",
                schema: "Security",
                columns: table => new
                {
                    Delegation_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    From_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    To_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Delegation_Scope_Type = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Delegation_Effective_From = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Delegation_Effective_To = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Delegation_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Delegation_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Delegation_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Delegation_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Delegation_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Delegation_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Delegation", x => x.Delegation_ID);
                    table.ForeignKey(
                        name: "FK_Delegation_User_Company_ID_From_User_ID",
                        columns: x => new { x.Company_ID, x.From_User_ID },
                        principalSchema: "Security",
                        principalTable: "User",
                        principalColumns: new[] { "Company_ID", "User_ID" });
                    table.ForeignKey(
                        name: "FK_Delegation_User_Company_ID_To_User_ID",
                        columns: x => new { x.Company_ID, x.To_User_ID },
                        principalSchema: "Security",
                        principalTable: "User",
                        principalColumns: new[] { "Company_ID", "User_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Delegation_Company_ID_From_User_ID",
                schema: "Security",
                table: "Delegation",
                columns: new[] { "Company_ID", "From_User_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Delegation_Company_ID_To_User_ID",
                schema: "Security",
                table: "Delegation",
                columns: new[] { "Company_ID", "To_User_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Delegation_To_User_ID_From_User_ID_Delegation_Effective_From",
                schema: "Security",
                table: "Delegation",
                columns: new[] { "To_User_ID", "From_User_ID", "Delegation_Effective_From" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Delegation",
                schema: "Security");
        }
    }
}
