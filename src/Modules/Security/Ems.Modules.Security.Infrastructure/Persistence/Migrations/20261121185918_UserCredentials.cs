using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Security.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UserCredentials : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "User_Credential",
                schema: "Security",
                columns: table => new
                {
                    User_Credential_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    User_Credential_Password_Hash = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    User_Credential_Password_Changed_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    User_Credential_Must_Change = table.Column<bool>(type: "bit", nullable: false),
                    User_Credential_Failed_Count = table.Column<int>(type: "int", nullable: false),
                    User_Credential_Lock_Level = table.Column<int>(type: "int", nullable: false),
                    User_Credential_Locked_Until = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    User_Credential_Last_Failed_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    User_Credential_Last_Login_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    User_Credential_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    User_Credential_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    User_Credential_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    User_Credential_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    User_Credential_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_User_Credential", x => x.User_Credential_ID);
                    table.ForeignKey(
                        name: "FK_User_Credential_User_Company_ID_User_ID",
                        columns: x => new { x.Company_ID, x.User_ID },
                        principalSchema: "Security",
                        principalTable: "User",
                        principalColumns: new[] { "Company_ID", "User_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_User_Credential_Company_ID_User_ID",
                schema: "Security",
                table: "User_Credential",
                columns: new[] { "Company_ID", "User_ID" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_User_Credential_User_ID",
                schema: "Security",
                table: "User_Credential",
                column: "User_ID");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "User_Credential",
                schema: "Security");
        }
    }
}
