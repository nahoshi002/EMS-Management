using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Customers.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SurveyInvitations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_Care_Program_Run_Company_ID_Care_Program_Run_ID",
                schema: "Customer",
                table: "Care_Program_Run",
                columns: new[] { "Company_ID", "Care_Program_Run_ID" });

            migrationBuilder.CreateTable(
                name: "Survey_Invitation",
                schema: "Customer",
                columns: table => new
                {
                    Survey_Invitation_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Customer_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Contact_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Care_Program_Run_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Survey_Invitation_Token_Hash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Survey_Invitation_Expires_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Survey_Invitation_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Survey_Invitation_Score = table.Column<int>(type: "int", nullable: true),
                    Survey_Invitation_Comment = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    Survey_Invitation_Answered_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Interaction_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Survey_Invitation_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Survey_Invitation_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Survey_Invitation_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Survey_Invitation_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Survey_Invitation_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Survey_Invitation", x => x.Survey_Invitation_ID);
                    table.ForeignKey(
                        name: "FK_Survey_Invitation_Care_Program_Run_Company_ID_Care_Program_Run_ID",
                        columns: x => new { x.Company_ID, x.Care_Program_Run_ID },
                        principalSchema: "Customer",
                        principalTable: "Care_Program_Run",
                        principalColumns: new[] { "Company_ID", "Care_Program_Run_ID" });
                    table.ForeignKey(
                        name: "FK_Survey_Invitation_Contact_Company_ID_Contact_ID",
                        columns: x => new { x.Company_ID, x.Contact_ID },
                        principalSchema: "Customer",
                        principalTable: "Contact",
                        principalColumns: new[] { "Company_ID", "Contact_ID" });
                    table.ForeignKey(
                        name: "FK_Survey_Invitation_Customer_Company_ID_Customer_ID",
                        columns: x => new { x.Company_ID, x.Customer_ID },
                        principalSchema: "Customer",
                        principalTable: "Customer",
                        principalColumns: new[] { "Company_ID", "Customer_ID" });
                    table.ForeignKey(
                        name: "FK_Survey_Invitation_Interaction_Company_ID_Interaction_ID",
                        columns: x => new { x.Company_ID, x.Interaction_ID },
                        principalSchema: "Customer",
                        principalTable: "Interaction",
                        principalColumns: new[] { "Company_ID", "Interaction_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Survey_Invitation_Company_ID_Care_Program_Run_ID",
                schema: "Customer",
                table: "Survey_Invitation",
                columns: new[] { "Company_ID", "Care_Program_Run_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Survey_Invitation_Company_ID_Contact_ID",
                schema: "Customer",
                table: "Survey_Invitation",
                columns: new[] { "Company_ID", "Contact_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Survey_Invitation_Company_ID_Customer_ID",
                schema: "Customer",
                table: "Survey_Invitation",
                columns: new[] { "Company_ID", "Customer_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Survey_Invitation_Company_ID_Interaction_ID",
                schema: "Customer",
                table: "Survey_Invitation",
                columns: new[] { "Company_ID", "Interaction_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Survey_Invitation_Company_ID_Survey_Invitation_Created_At",
                schema: "Customer",
                table: "Survey_Invitation",
                columns: new[] { "Company_ID", "Survey_Invitation_Created_At" });

            migrationBuilder.CreateIndex(
                name: "IX_Survey_Invitation_Survey_Invitation_Token_Hash",
                schema: "Customer",
                table: "Survey_Invitation",
                column: "Survey_Invitation_Token_Hash",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Survey_Invitation",
                schema: "Customer");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Care_Program_Run_Company_ID_Care_Program_Run_ID",
                schema: "Customer",
                table: "Care_Program_Run");
        }
    }
}
