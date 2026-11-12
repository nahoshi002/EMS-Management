using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Communication.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "Communication");

            migrationBuilder.CreateTable(
                name: "Email_Template",
                schema: "Communication",
                columns: table => new
                {
                    Email_Template_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Email_Template_Code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Email_Template_Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Email_Template_Module_Code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Email_Template_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Email_Template_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Email_Template_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Email_Template_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Email_Template_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Email_Template_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Email_Template", x => x.Email_Template_ID);
                    table.UniqueConstraint("AK_Email_Template_Company_ID_Email_Template_ID", x => new { x.Company_ID, x.Email_Template_ID });
                });

            migrationBuilder.CreateTable(
                name: "Notification",
                schema: "Communication",
                columns: table => new
                {
                    Notification_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Notification_Source_Type = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Notification_Source_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Notification_Title = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Notification_Read_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Notification_Deduplication_Key = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Notification_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Notification_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Notification_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Notification_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Notification_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Notification", x => x.Notification_ID);
                });

            migrationBuilder.CreateTable(
                name: "Email_Template_Version",
                schema: "Communication",
                columns: table => new
                {
                    Email_Template_Version_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Email_Template_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Email_Template_Version_Version_Number = table.Column<int>(type: "int", nullable: false),
                    Email_Template_Version_Subject = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Email_Template_Version_Body = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Email_Template_Version_Allowed_Variables = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Email_Template_Version_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Email_Template_Version_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Email_Template_Version_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Email_Template_Version_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Email_Template_Version_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Email_Template_Version_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Email_Template_Version", x => x.Email_Template_Version_ID);
                    table.UniqueConstraint("AK_Email_Template_Version_Company_ID_Email_Template_Version_ID", x => new { x.Company_ID, x.Email_Template_Version_ID });
                    table.ForeignKey(
                        name: "FK_Email_Template_Version_Email_Template_Company_ID_Email_Template_ID",
                        columns: x => new { x.Company_ID, x.Email_Template_ID },
                        principalSchema: "Communication",
                        principalTable: "Email_Template",
                        principalColumns: new[] { "Company_ID", "Email_Template_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Email_Campaign",
                schema: "Communication",
                columns: table => new
                {
                    Email_Campaign_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Email_Template_Version_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Email_Campaign_Subject = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Email_Campaign_Body = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Email_Campaign_Scheduled_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Email_Campaign_Approved_Content_Hash = table.Column<string>(type: "char(64)", unicode: false, fixedLength: true, maxLength: 64, nullable: true),
                    Email_Campaign_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Email_Campaign_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Email_Campaign_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Email_Campaign_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Email_Campaign_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Email_Campaign_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Email_Campaign", x => x.Email_Campaign_ID);
                    table.UniqueConstraint("AK_Email_Campaign_Company_ID_Email_Campaign_ID", x => new { x.Company_ID, x.Email_Campaign_ID });
                    table.ForeignKey(
                        name: "FK_Email_Campaign_Email_Template_Version_Company_ID_Email_Template_Version_ID",
                        columns: x => new { x.Company_ID, x.Email_Template_Version_ID },
                        principalSchema: "Communication",
                        principalTable: "Email_Template_Version",
                        principalColumns: new[] { "Company_ID", "Email_Template_Version_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Email_Recipient",
                schema: "Communication",
                columns: table => new
                {
                    Email_Recipient_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Email_Campaign_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Contact_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Email_Recipient_Address = table.Column<string>(type: "nvarchar(320)", maxLength: 320, nullable: false),
                    Email_Recipient_Personalization_Snapshot = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Email_Recipient_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Email_Recipient_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Email_Recipient_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Email_Recipient_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Email_Recipient_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Email_Recipient_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Email_Recipient", x => x.Email_Recipient_ID);
                    table.UniqueConstraint("AK_Email_Recipient_Company_ID_Email_Recipient_ID", x => new { x.Company_ID, x.Email_Recipient_ID });
                    table.ForeignKey(
                        name: "FK_Email_Recipient_Email_Campaign_Company_ID_Email_Campaign_ID",
                        columns: x => new { x.Company_ID, x.Email_Campaign_ID },
                        principalSchema: "Communication",
                        principalTable: "Email_Campaign",
                        principalColumns: new[] { "Company_ID", "Email_Campaign_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Email_Message",
                schema: "Communication",
                columns: table => new
                {
                    Email_Message_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Email_Campaign_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Email_Recipient_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Email_Message_Rendered_Subject = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Email_Message_Rendered_Body = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Email_Message_Attachment_Snapshot = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Email_Message_Provider_Message_ID = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    Email_Message_Status = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Email_Message_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Email_Message_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Email_Message_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Email_Message_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Email_Message_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Email_Message", x => x.Email_Message_ID);
                    table.UniqueConstraint("AK_Email_Message_Company_ID_Email_Message_ID", x => new { x.Company_ID, x.Email_Message_ID });
                    table.ForeignKey(
                        name: "FK_Email_Message_Email_Campaign_Company_ID_Email_Campaign_ID",
                        columns: x => new { x.Company_ID, x.Email_Campaign_ID },
                        principalSchema: "Communication",
                        principalTable: "Email_Campaign",
                        principalColumns: new[] { "Company_ID", "Email_Campaign_ID" });
                    table.ForeignKey(
                        name: "FK_Email_Message_Email_Recipient_Company_ID_Email_Recipient_ID",
                        columns: x => new { x.Company_ID, x.Email_Recipient_ID },
                        principalSchema: "Communication",
                        principalTable: "Email_Recipient",
                        principalColumns: new[] { "Company_ID", "Email_Recipient_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Email_Attempt",
                schema: "Communication",
                columns: table => new
                {
                    Email_Attempt_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Email_Message_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Email_Attempt_Attempt_Number = table.Column<int>(type: "int", nullable: false),
                    Email_Attempt_Occurred_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Email_Attempt_Result = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Email_Attempt_Provider_Response_Code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Email_Attempt_Error_Summary = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Email_Attempt_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Email_Attempt_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Email_Attempt", x => x.Email_Attempt_ID);
                    table.ForeignKey(
                        name: "FK_Email_Attempt_Email_Message_Company_ID_Email_Message_ID",
                        columns: x => new { x.Company_ID, x.Email_Message_ID },
                        principalSchema: "Communication",
                        principalTable: "Email_Message",
                        principalColumns: new[] { "Company_ID", "Email_Message_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Email_Attempt_Company_ID_Email_Message_ID",
                schema: "Communication",
                table: "Email_Attempt",
                columns: new[] { "Company_ID", "Email_Message_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Email_Campaign_Company_ID_Email_Template_Version_ID",
                schema: "Communication",
                table: "Email_Campaign",
                columns: new[] { "Company_ID", "Email_Template_Version_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Email_Message_Company_ID_Email_Campaign_ID_Email_Message_Status",
                schema: "Communication",
                table: "Email_Message",
                columns: new[] { "Company_ID", "Email_Campaign_ID", "Email_Message_Status" });

            migrationBuilder.CreateIndex(
                name: "IX_Email_Message_Company_ID_Email_Recipient_ID",
                schema: "Communication",
                table: "Email_Message",
                columns: new[] { "Company_ID", "Email_Recipient_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Email_Recipient_Company_ID_Email_Campaign_ID_Email_Recipient_Status",
                schema: "Communication",
                table: "Email_Recipient",
                columns: new[] { "Company_ID", "Email_Campaign_ID", "Email_Recipient_Status" });

            migrationBuilder.CreateIndex(
                name: "IX_Email_Recipient_Contact_ID",
                schema: "Communication",
                table: "Email_Recipient",
                column: "Contact_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Email_Recipient_Employee_ID",
                schema: "Communication",
                table: "Email_Recipient",
                column: "Employee_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Email_Template_Company_ID_Email_Template_Code",
                schema: "Communication",
                table: "Email_Template",
                columns: new[] { "Company_ID", "Email_Template_Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Email_Template_Version_Company_ID_Email_Template_ID_Email_Template_Version_Version_Number",
                schema: "Communication",
                table: "Email_Template_Version",
                columns: new[] { "Company_ID", "Email_Template_ID", "Email_Template_Version_Version_Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Notification_Company_ID_User_ID_Notification_Read_At",
                schema: "Communication",
                table: "Notification",
                columns: new[] { "Company_ID", "User_ID", "Notification_Read_At" });

            migrationBuilder.CreateIndex(
                name: "IX_Notification_Notification_Deduplication_Key",
                schema: "Communication",
                table: "Notification",
                column: "Notification_Deduplication_Key",
                unique: true,
                filter: "[Notification_Deduplication_Key] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Notification_Notification_Source_Type_Notification_Source_ID",
                schema: "Communication",
                table: "Notification",
                columns: new[] { "Notification_Source_Type", "Notification_Source_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Notification_User_ID",
                schema: "Communication",
                table: "Notification",
                column: "User_ID");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Email_Attempt",
                schema: "Communication");

            migrationBuilder.DropTable(
                name: "Notification",
                schema: "Communication");

            migrationBuilder.DropTable(
                name: "Email_Message",
                schema: "Communication");

            migrationBuilder.DropTable(
                name: "Email_Recipient",
                schema: "Communication");

            migrationBuilder.DropTable(
                name: "Email_Campaign",
                schema: "Communication");

            migrationBuilder.DropTable(
                name: "Email_Template_Version",
                schema: "Communication");

            migrationBuilder.DropTable(
                name: "Email_Template",
                schema: "Communication");
        }
    }
}
