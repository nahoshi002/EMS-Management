using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Customers.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "Customer");

            migrationBuilder.CreateTable(
                name: "Contact",
                schema: "Customer",
                columns: table => new
                {
                    Contact_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Partner_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Contact_Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Contact_Email = table.Column<string>(type: "nvarchar(320)", maxLength: 320, nullable: true),
                    Contact_Phone = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    Contact_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Contact_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Contact_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Contact_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Contact_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Contact_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Contact", x => x.Contact_ID);
                    table.UniqueConstraint("AK_Contact_Company_ID_Contact_ID", x => new { x.Company_ID, x.Contact_ID });
                });

            migrationBuilder.CreateTable(
                name: "Customer",
                schema: "Customer",
                columns: table => new
                {
                    Customer_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Partner_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Owner_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Customer_Segment = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Customer_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Customer_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Customer_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Customer_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Customer_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Customer_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Customer", x => x.Customer_ID);
                    table.UniqueConstraint("AK_Customer_Company_ID_Customer_ID", x => new { x.Company_ID, x.Customer_ID });
                });

            migrationBuilder.CreateTable(
                name: "Interaction",
                schema: "Customer",
                columns: table => new
                {
                    Interaction_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Customer_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Contact_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Email_Message_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Interaction_Type = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Interaction_Occurred_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Interaction_Result = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Interaction_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Interaction_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Interaction_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Interaction_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Interaction_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Interaction", x => x.Interaction_ID);
                    table.UniqueConstraint("AK_Interaction_Company_ID_Interaction_ID", x => new { x.Company_ID, x.Interaction_ID });
                    table.ForeignKey(
                        name: "FK_Interaction_Contact_Company_ID_Contact_ID",
                        columns: x => new { x.Company_ID, x.Contact_ID },
                        principalSchema: "Customer",
                        principalTable: "Contact",
                        principalColumns: new[] { "Company_ID", "Contact_ID" });
                    table.ForeignKey(
                        name: "FK_Interaction_Customer_Company_ID_Customer_ID",
                        columns: x => new { x.Company_ID, x.Customer_ID },
                        principalSchema: "Customer",
                        principalTable: "Customer",
                        principalColumns: new[] { "Company_ID", "Customer_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Opportunity",
                schema: "Customer",
                columns: table => new
                {
                    Opportunity_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Customer_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Opportunity_Name = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Opportunity_Stage = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Opportunity_Expected_Amount = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: true),
                    Opportunity_Probability = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: true),
                    Opportunity_Expected_Close_Date = table.Column<DateOnly>(type: "date", nullable: true),
                    Opportunity_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Opportunity_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Opportunity_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Opportunity_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Opportunity_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Opportunity_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Opportunity", x => x.Opportunity_ID);
                    table.ForeignKey(
                        name: "FK_Opportunity_Customer_Company_ID_Customer_ID",
                        columns: x => new { x.Company_ID, x.Customer_ID },
                        principalSchema: "Customer",
                        principalTable: "Customer",
                        principalColumns: new[] { "Company_ID", "Customer_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Customer_Care_Task",
                schema: "Customer",
                columns: table => new
                {
                    Customer_Care_Task_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Customer_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Interaction_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Customer_Care_Task_Title = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Owner_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Customer_Care_Task_Due_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Customer_Care_Task_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Result_Interaction_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Customer_Care_Task_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Customer_Care_Task_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Customer_Care_Task_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Customer_Care_Task_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Customer_Care_Task_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Customer_Care_Task", x => x.Customer_Care_Task_ID);
                    table.ForeignKey(
                        name: "FK_Customer_Care_Task_Customer_Company_ID_Customer_ID",
                        columns: x => new { x.Company_ID, x.Customer_ID },
                        principalSchema: "Customer",
                        principalTable: "Customer",
                        principalColumns: new[] { "Company_ID", "Customer_ID" });
                    table.ForeignKey(
                        name: "FK_Customer_Care_Task_Interaction_Company_ID_Interaction_ID",
                        columns: x => new { x.Company_ID, x.Interaction_ID },
                        principalSchema: "Customer",
                        principalTable: "Interaction",
                        principalColumns: new[] { "Company_ID", "Interaction_ID" });
                    table.ForeignKey(
                        name: "FK_Customer_Care_Task_Interaction_Company_ID_Result_Interaction_ID",
                        columns: x => new { x.Company_ID, x.Result_Interaction_ID },
                        principalSchema: "Customer",
                        principalTable: "Interaction",
                        principalColumns: new[] { "Company_ID", "Interaction_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Contact_Contact_Email",
                schema: "Customer",
                table: "Contact",
                column: "Contact_Email");

            migrationBuilder.CreateIndex(
                name: "IX_Contact_Partner_ID",
                schema: "Customer",
                table: "Contact",
                column: "Partner_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Customer_Company_ID_Partner_ID",
                schema: "Customer",
                table: "Customer",
                columns: new[] { "Company_ID", "Partner_ID" },
                unique: true,
                filter: "[Customer_Status] <> N'Merged'");

            migrationBuilder.CreateIndex(
                name: "IX_Customer_Owner_User_ID",
                schema: "Customer",
                table: "Customer",
                column: "Owner_User_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Customer_Partner_ID",
                schema: "Customer",
                table: "Customer",
                column: "Partner_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Customer_Care_Task_Company_ID_Customer_ID",
                schema: "Customer",
                table: "Customer_Care_Task",
                columns: new[] { "Company_ID", "Customer_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Customer_Care_Task_Company_ID_Interaction_ID",
                schema: "Customer",
                table: "Customer_Care_Task",
                columns: new[] { "Company_ID", "Interaction_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Customer_Care_Task_Company_ID_Result_Interaction_ID",
                schema: "Customer",
                table: "Customer_Care_Task",
                columns: new[] { "Company_ID", "Result_Interaction_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Customer_Care_Task_Owner_User_ID",
                schema: "Customer",
                table: "Customer_Care_Task",
                column: "Owner_User_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Interaction_Company_ID_Contact_ID",
                schema: "Customer",
                table: "Interaction",
                columns: new[] { "Company_ID", "Contact_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Interaction_Company_ID_Customer_ID",
                schema: "Customer",
                table: "Interaction",
                columns: new[] { "Company_ID", "Customer_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Interaction_Company_ID_Email_Message_ID",
                schema: "Customer",
                table: "Interaction",
                columns: new[] { "Company_ID", "Email_Message_ID" },
                unique: true,
                filter: "[Email_Message_ID] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Interaction_Email_Message_ID",
                schema: "Customer",
                table: "Interaction",
                column: "Email_Message_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Opportunity_Company_ID_Customer_ID",
                schema: "Customer",
                table: "Opportunity",
                columns: new[] { "Company_ID", "Customer_ID" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Customer_Care_Task",
                schema: "Customer");

            migrationBuilder.DropTable(
                name: "Opportunity",
                schema: "Customer");

            migrationBuilder.DropTable(
                name: "Interaction",
                schema: "Customer");

            migrationBuilder.DropTable(
                name: "Contact",
                schema: "Customer");

            migrationBuilder.DropTable(
                name: "Customer",
                schema: "Customer");
        }
    }
}
