using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Communication.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ZaloTemplatesFollowers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Channel_Message_Fallback_Address",
                schema: "Communication",
                table: "Channel_Message",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "Channel_Message_Fallback_Of_ID",
                schema: "Communication",
                table: "Channel_Message",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Channel_Message_Variables",
                schema: "Communication",
                table: "Channel_Message",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "Zalo_Template_ID",
                schema: "Communication",
                table: "Channel_Message",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Zalo_OA_Follower",
                schema: "Communication",
                columns: table => new
                {
                    Zalo_OA_Follower_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Zalo_OA_Follower_User_ID = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Zalo_OA_Follower_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Zalo_OA_Follower_Source = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    Zalo_OA_Follower_Followed_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Zalo_OA_Follower_Unfollowed_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Zalo_OA_Follower_Last_Interaction_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Zalo_OA_Follower_Shared_Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Zalo_OA_Follower_Shared_Phone = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    Zalo_OA_Follower_Shared_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Zalo_OA_Follower_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Zalo_OA_Follower_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Zalo_OA_Follower_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Zalo_OA_Follower_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Zalo_OA_Follower_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Zalo_OA_Follower", x => x.Zalo_OA_Follower_ID);
                });

            migrationBuilder.CreateTable(
                name: "Zalo_Template",
                schema: "Communication",
                columns: table => new
                {
                    Zalo_Template_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Zalo_Template_Zalo_ID = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Zalo_Template_Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Zalo_Template_Zalo_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    Zalo_Template_Tag = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    Zalo_Template_Price = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    Zalo_Template_Params = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Zalo_Template_Param_Map = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Zalo_Template_Preview_Url = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Zalo_Template_Is_Fallback = table.Column<bool>(type: "bit", nullable: false),
                    Zalo_Template_Last_Synced_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Zalo_Template_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Zalo_Template_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Zalo_Template_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Zalo_Template_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Zalo_Template_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Zalo_Template_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Zalo_Template", x => x.Zalo_Template_ID);
                    table.UniqueConstraint("AK_Zalo_Template_Company_ID_Zalo_Template_ID", x => new { x.Company_ID, x.Zalo_Template_ID });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Channel_Message_Company_ID_Zalo_Template_ID",
                schema: "Communication",
                table: "Channel_Message",
                columns: new[] { "Company_ID", "Zalo_Template_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Zalo_OA_Follower_Company_ID_Zalo_OA_Follower_User_ID",
                schema: "Communication",
                table: "Zalo_OA_Follower",
                columns: new[] { "Company_ID", "Zalo_OA_Follower_User_ID" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Zalo_Template_Company_ID_Zalo_Template_Zalo_ID",
                schema: "Communication",
                table: "Zalo_Template",
                columns: new[] { "Company_ID", "Zalo_Template_Zalo_ID" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Channel_Message_Zalo_Template_Company_ID_Zalo_Template_ID",
                schema: "Communication",
                table: "Channel_Message",
                columns: new[] { "Company_ID", "Zalo_Template_ID" },
                principalSchema: "Communication",
                principalTable: "Zalo_Template",
                principalColumns: new[] { "Company_ID", "Zalo_Template_ID" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Channel_Message_Zalo_Template_Company_ID_Zalo_Template_ID",
                schema: "Communication",
                table: "Channel_Message");

            migrationBuilder.DropTable(
                name: "Zalo_OA_Follower",
                schema: "Communication");

            migrationBuilder.DropTable(
                name: "Zalo_Template",
                schema: "Communication");

            migrationBuilder.DropIndex(
                name: "IX_Channel_Message_Company_ID_Zalo_Template_ID",
                schema: "Communication",
                table: "Channel_Message");

            migrationBuilder.DropColumn(
                name: "Channel_Message_Fallback_Address",
                schema: "Communication",
                table: "Channel_Message");

            migrationBuilder.DropColumn(
                name: "Channel_Message_Fallback_Of_ID",
                schema: "Communication",
                table: "Channel_Message");

            migrationBuilder.DropColumn(
                name: "Channel_Message_Variables",
                schema: "Communication",
                table: "Channel_Message");

            migrationBuilder.DropColumn(
                name: "Zalo_Template_ID",
                schema: "Communication",
                table: "Channel_Message");
        }
    }
}
