using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Communication.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ChannelMessages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Channel_Message",
                schema: "Communication",
                columns: table => new
                {
                    Channel_Message_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Channel_Message_Channel = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Channel_Message_Address = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Contact_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Channel_Message_Body = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    Channel_Message_Source_Type = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Channel_Message_Source_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Channel_Message_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Channel_Message_Attempt_Count = table.Column<int>(type: "int", nullable: false),
                    Channel_Message_Next_Attempt_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Channel_Message_Provider_Message_ID = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Channel_Message_Last_Error = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Channel_Message_Sent_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Channel_Message_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Channel_Message_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Channel_Message_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Channel_Message_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Channel_Message_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Channel_Message", x => x.Channel_Message_ID);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Channel_Message_Channel_Message_Source_Type_Channel_Message_Source_ID",
                schema: "Communication",
                table: "Channel_Message",
                columns: new[] { "Channel_Message_Source_Type", "Channel_Message_Source_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Channel_Message_Company_ID_Channel_Message_Status_Channel_Message_Next_Attempt_At",
                schema: "Communication",
                table: "Channel_Message",
                columns: new[] { "Company_ID", "Channel_Message_Status", "Channel_Message_Next_Attempt_At" });

            migrationBuilder.CreateIndex(
                name: "IX_Channel_Message_Company_ID_Contact_ID",
                schema: "Communication",
                table: "Channel_Message",
                columns: new[] { "Company_ID", "Contact_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Channel_Message_Contact_ID",
                schema: "Communication",
                table: "Channel_Message",
                column: "Contact_ID");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Channel_Message",
                schema: "Communication");
        }
    }
}
