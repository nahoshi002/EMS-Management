using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Cases.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "Service");

            migrationBuilder.CreateTable(
                name: "SLA_Policy",
                schema: "Service",
                columns: table => new
                {
                    SLA_Policy_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SLA_Policy_Code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    SLA_Policy_Version_Number = table.Column<int>(type: "int", nullable: false),
                    SLA_Policy_Response_Minutes = table.Column<int>(type: "int", nullable: false),
                    SLA_Policy_Resolution_Minutes = table.Column<int>(type: "int", nullable: false),
                    SLA_Policy_Calendar_Definition = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    SLA_Policy_Pause_States = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    SLA_Policy_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    SLA_Policy_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SLA_Policy_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    SLA_Policy_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SLA_Policy_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SLA_Policy", x => x.SLA_Policy_ID);
                    table.UniqueConstraint("AK_SLA_Policy_Company_ID_SLA_Policy_ID", x => new { x.Company_ID, x.SLA_Policy_ID });
                });

            migrationBuilder.CreateTable(
                name: "Case",
                schema: "Service",
                columns: table => new
                {
                    Case_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Customer_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Employee_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Case_Number = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Case_Type = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Case_Priority = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Owner_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Case_Classification = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Case_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    SLA_Policy_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Case_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Case_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Case_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Case_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Case_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Case", x => x.Case_ID);
                    table.UniqueConstraint("AK_Case_Company_ID_Case_ID", x => new { x.Company_ID, x.Case_ID });
                    table.ForeignKey(
                        name: "FK_Case_SLA_Policy_Company_ID_SLA_Policy_ID",
                        columns: x => new { x.Company_ID, x.SLA_Policy_ID },
                        principalSchema: "Service",
                        principalTable: "SLA_Policy",
                        principalColumns: new[] { "Company_ID", "SLA_Policy_ID" });
                });

            migrationBuilder.CreateTable(
                name: "SLA_Policy_State",
                schema: "Service",
                columns: table => new
                {
                    SLA_Policy_State_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SLA_Policy_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SLA_Policy_State_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    SLA_Policy_State_Approved_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    SLA_Policy_State_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    SLA_Policy_State_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SLA_Policy_State_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    SLA_Policy_State_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SLA_Policy_State_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SLA_Policy_State", x => x.SLA_Policy_State_ID);
                    table.ForeignKey(
                        name: "FK_SLA_Policy_State_SLA_Policy_Company_ID_SLA_Policy_ID",
                        columns: x => new { x.Company_ID, x.SLA_Policy_ID },
                        principalSchema: "Service",
                        principalTable: "SLA_Policy",
                        principalColumns: new[] { "Company_ID", "SLA_Policy_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Case_Activity",
                schema: "Service",
                columns: table => new
                {
                    Case_Activity_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Case_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Case_Activity_Type = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Case_Activity_Visibility = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Case_Activity_Content = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Case_Activity_Occurred_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Case_Activity_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Case_Activity_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Case_Activity", x => x.Case_Activity_ID);
                    table.ForeignKey(
                        name: "FK_Case_Activity_Case_Company_ID_Case_ID",
                        columns: x => new { x.Company_ID, x.Case_ID },
                        principalSchema: "Service",
                        principalTable: "Case",
                        principalColumns: new[] { "Company_ID", "Case_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Case_Feedback",
                schema: "Service",
                columns: table => new
                {
                    Case_Feedback_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Case_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Case_Feedback_Cause_Category = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Case_Feedback_Satisfaction = table.Column<int>(type: "int", nullable: true),
                    Case_Feedback_Note = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    Case_Feedback_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Case_Feedback_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Case_Feedback_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Case_Feedback_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Case_Feedback_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Case_Feedback", x => x.Case_Feedback_ID);
                    table.ForeignKey(
                        name: "FK_Case_Feedback_Case_Company_ID_Case_ID",
                        columns: x => new { x.Company_ID, x.Case_ID },
                        principalSchema: "Service",
                        principalTable: "Case",
                        principalColumns: new[] { "Company_ID", "Case_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Case_Link",
                schema: "Service",
                columns: table => new
                {
                    Case_Link_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Case_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Case_Link_Source_Type = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Case_Link_Source_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Case_Link_Role = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Case_Link_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Case_Link_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Case_Link_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Case_Link_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Case_Link_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Case_Link_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Case_Link", x => x.Case_Link_ID);
                    table.ForeignKey(
                        name: "FK_Case_Link_Case_Company_ID_Case_ID",
                        columns: x => new { x.Company_ID, x.Case_ID },
                        principalSchema: "Service",
                        principalTable: "Case",
                        principalColumns: new[] { "Company_ID", "Case_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Case_Participant",
                schema: "Service",
                columns: table => new
                {
                    Case_Participant_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Case_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Case_Participant_Role = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Case_Participant_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Case_Participant_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Case_Participant_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Case_Participant_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Case_Participant_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Case_Participant_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Case_Participant", x => x.Case_Participant_ID);
                    table.ForeignKey(
                        name: "FK_Case_Participant_Case_Company_ID_Case_ID",
                        columns: x => new { x.Company_ID, x.Case_ID },
                        principalSchema: "Service",
                        principalTable: "Case",
                        principalColumns: new[] { "Company_ID", "Case_ID" });
                });

            migrationBuilder.CreateTable(
                name: "SLA_Event",
                schema: "Service",
                columns: table => new
                {
                    SLA_Event_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Case_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SLA_Policy_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SLA_Event_Type = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    SLA_Event_Occurred_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    SLA_Event_Reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SLA_Event_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    SLA_Event_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SLA_Event", x => x.SLA_Event_ID);
                    table.ForeignKey(
                        name: "FK_SLA_Event_Case_Company_ID_Case_ID",
                        columns: x => new { x.Company_ID, x.Case_ID },
                        principalSchema: "Service",
                        principalTable: "Case",
                        principalColumns: new[] { "Company_ID", "Case_ID" });
                    table.ForeignKey(
                        name: "FK_SLA_Event_SLA_Policy_Company_ID_SLA_Policy_ID",
                        columns: x => new { x.Company_ID, x.SLA_Policy_ID },
                        principalSchema: "Service",
                        principalTable: "SLA_Policy",
                        principalColumns: new[] { "Company_ID", "SLA_Policy_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Case_Company_ID_Case_Number",
                schema: "Service",
                table: "Case",
                columns: new[] { "Company_ID", "Case_Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Case_Company_ID_SLA_Policy_ID",
                schema: "Service",
                table: "Case",
                columns: new[] { "Company_ID", "SLA_Policy_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Case_Customer_ID",
                schema: "Service",
                table: "Case",
                column: "Customer_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Case_Employee_ID",
                schema: "Service",
                table: "Case",
                column: "Employee_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Case_Owner_User_ID",
                schema: "Service",
                table: "Case",
                column: "Owner_User_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Case_Activity_Company_ID_Case_ID",
                schema: "Service",
                table: "Case_Activity",
                columns: new[] { "Company_ID", "Case_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Case_Feedback_Company_ID_Case_ID",
                schema: "Service",
                table: "Case_Feedback",
                columns: new[] { "Company_ID", "Case_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Case_Link_Case_Link_Source_Type_Case_Link_Source_ID",
                schema: "Service",
                table: "Case_Link",
                columns: new[] { "Case_Link_Source_Type", "Case_Link_Source_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Case_Link_Company_ID_Case_ID",
                schema: "Service",
                table: "Case_Link",
                columns: new[] { "Company_ID", "Case_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Case_Participant_Company_ID_Case_ID",
                schema: "Service",
                table: "Case_Participant",
                columns: new[] { "Company_ID", "Case_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Case_Participant_User_ID",
                schema: "Service",
                table: "Case_Participant",
                column: "User_ID");

            migrationBuilder.CreateIndex(
                name: "IX_SLA_Event_Company_ID_Case_ID",
                schema: "Service",
                table: "SLA_Event",
                columns: new[] { "Company_ID", "Case_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_SLA_Event_Company_ID_SLA_Policy_ID",
                schema: "Service",
                table: "SLA_Event",
                columns: new[] { "Company_ID", "SLA_Policy_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_SLA_Policy_Company_ID_SLA_Policy_Code_SLA_Policy_Version_Number",
                schema: "Service",
                table: "SLA_Policy",
                columns: new[] { "Company_ID", "SLA_Policy_Code", "SLA_Policy_Version_Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SLA_Policy_State_Company_ID_SLA_Policy_ID",
                schema: "Service",
                table: "SLA_Policy_State",
                columns: new[] { "Company_ID", "SLA_Policy_ID" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Case_Activity",
                schema: "Service");

            migrationBuilder.DropTable(
                name: "Case_Feedback",
                schema: "Service");

            migrationBuilder.DropTable(
                name: "Case_Link",
                schema: "Service");

            migrationBuilder.DropTable(
                name: "Case_Participant",
                schema: "Service");

            migrationBuilder.DropTable(
                name: "SLA_Event",
                schema: "Service");

            migrationBuilder.DropTable(
                name: "SLA_Policy_State",
                schema: "Service");

            migrationBuilder.DropTable(
                name: "Case",
                schema: "Service");

            migrationBuilder.DropTable(
                name: "SLA_Policy",
                schema: "Service");
        }
    }
}
