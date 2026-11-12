using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Risks.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "Risk");

            migrationBuilder.CreateTable(
                name: "Incident",
                schema: "Risk",
                columns: table => new
                {
                    Incident_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Equipment_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Case_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Incident_Occurred_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Incident_Description = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Incident_Root_Cause = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Incident_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Incident_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Incident_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Incident_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Incident_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Incident_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Incident", x => x.Incident_ID);
                    table.UniqueConstraint("AK_Incident_Company_ID_Incident_ID", x => new { x.Company_ID, x.Incident_ID });
                });

            migrationBuilder.CreateTable(
                name: "Risk",
                schema: "Risk",
                columns: table => new
                {
                    Risk_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Risk_Code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Risk_Name = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Owner_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Risk_Context = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Risk_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Risk_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Risk_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Risk_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Risk_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Risk_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Risk", x => x.Risk_ID);
                    table.UniqueConstraint("AK_Risk_Company_ID_Risk_ID", x => new { x.Company_ID, x.Risk_ID });
                });

            migrationBuilder.CreateTable(
                name: "Corrective_Action",
                schema: "Risk",
                columns: table => new
                {
                    Corrective_Action_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Risk_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Incident_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Project_Task_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Owner_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Corrective_Action_Due_Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Corrective_Action_Effectiveness_Result = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Corrective_Action_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Corrective_Action_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Corrective_Action_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Corrective_Action_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Corrective_Action_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Corrective_Action_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Corrective_Action", x => x.Corrective_Action_ID);
                    table.UniqueConstraint("AK_Corrective_Action_Company_ID_Corrective_Action_ID", x => new { x.Company_ID, x.Corrective_Action_ID });
                    table.ForeignKey(
                        name: "FK_Corrective_Action_Incident_Company_ID_Incident_ID",
                        columns: x => new { x.Company_ID, x.Incident_ID },
                        principalSchema: "Risk",
                        principalTable: "Incident",
                        principalColumns: new[] { "Company_ID", "Incident_ID" });
                    table.ForeignKey(
                        name: "FK_Corrective_Action_Risk_Company_ID_Risk_ID",
                        columns: x => new { x.Company_ID, x.Risk_ID },
                        principalSchema: "Risk",
                        principalTable: "Risk",
                        principalColumns: new[] { "Company_ID", "Risk_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Risk_Assessment",
                schema: "Risk",
                columns: table => new
                {
                    Risk_Assessment_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Risk_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Risk_Assessment_Criteria_Version = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Risk_Assessment_Likelihood = table.Column<int>(type: "int", nullable: false),
                    Risk_Assessment_Impact = table.Column<int>(type: "int", nullable: false),
                    Risk_Assessment_Residual_Level = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Risk_Assessment_Assessed_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Risk_Assessment_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Risk_Assessment_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Risk_Assessment", x => x.Risk_Assessment_ID);
                    table.UniqueConstraint("AK_Risk_Assessment_Company_ID_Risk_Assessment_ID", x => new { x.Company_ID, x.Risk_Assessment_ID });
                    table.ForeignKey(
                        name: "FK_Risk_Assessment_Risk_Company_ID_Risk_ID",
                        columns: x => new { x.Company_ID, x.Risk_ID },
                        principalSchema: "Risk",
                        principalTable: "Risk",
                        principalColumns: new[] { "Company_ID", "Risk_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Risk_Incident",
                schema: "Risk",
                columns: table => new
                {
                    Risk_Incident_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Risk_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Incident_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Risk_Incident_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Risk_Incident_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Risk_Incident_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Risk_Incident_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Risk_Incident_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Risk_Incident_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Risk_Incident", x => x.Risk_Incident_ID);
                    table.ForeignKey(
                        name: "FK_Risk_Incident_Incident_Company_ID_Incident_ID",
                        columns: x => new { x.Company_ID, x.Incident_ID },
                        principalSchema: "Risk",
                        principalTable: "Incident",
                        principalColumns: new[] { "Company_ID", "Incident_ID" });
                    table.ForeignKey(
                        name: "FK_Risk_Incident_Risk_Company_ID_Risk_ID",
                        columns: x => new { x.Company_ID, x.Risk_ID },
                        principalSchema: "Risk",
                        principalTable: "Risk",
                        principalColumns: new[] { "Company_ID", "Risk_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Risk_Link",
                schema: "Risk",
                columns: table => new
                {
                    Risk_Link_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Risk_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Risk_Link_Source_Type = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Risk_Link_Source_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Risk_Link_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Risk_Link_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Risk_Link_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Risk_Link_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Risk_Link_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Risk_Link_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Risk_Link", x => x.Risk_Link_ID);
                    table.ForeignKey(
                        name: "FK_Risk_Link_Risk_Company_ID_Risk_ID",
                        columns: x => new { x.Company_ID, x.Risk_ID },
                        principalSchema: "Risk",
                        principalTable: "Risk",
                        principalColumns: new[] { "Company_ID", "Risk_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Risk_Review",
                schema: "Risk",
                columns: table => new
                {
                    Risk_Review_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Risk_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Risk_Assessment_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Risk_Review_Decision = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Risk_Review_Note = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    Risk_Review_Next_Review_Date = table.Column<DateOnly>(type: "date", nullable: true),
                    Risk_Review_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Risk_Review_Decided_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Risk_Review_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Risk_Review_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Risk_Review_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Risk_Review_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Risk_Review_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Risk_Review", x => x.Risk_Review_ID);
                    table.UniqueConstraint("AK_Risk_Review_Company_ID_Risk_Review_ID", x => new { x.Company_ID, x.Risk_Review_ID });
                    table.ForeignKey(
                        name: "FK_Risk_Review_Risk_Assessment_Company_ID_Risk_Assessment_ID",
                        columns: x => new { x.Company_ID, x.Risk_Assessment_ID },
                        principalSchema: "Risk",
                        principalTable: "Risk_Assessment",
                        principalColumns: new[] { "Company_ID", "Risk_Assessment_ID" });
                    table.ForeignKey(
                        name: "FK_Risk_Review_Risk_Company_ID_Risk_ID",
                        columns: x => new { x.Company_ID, x.Risk_ID },
                        principalSchema: "Risk",
                        principalTable: "Risk",
                        principalColumns: new[] { "Company_ID", "Risk_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Corrective_Action_Detail",
                schema: "Risk",
                columns: table => new
                {
                    Corrective_Action_Detail_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Corrective_Action_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Risk_Review_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Corrective_Action_Detail_Title = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Corrective_Action_Detail_Description = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Corrective_Action_Detail_Estimated_Cost = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    Corrective_Action_Detail_Actual_Cost = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    Corrective_Action_Detail_Currency_Code = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: true),
                    Corrective_Action_Detail_Completion_Note = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    Corrective_Action_Detail_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Corrective_Action_Detail_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Corrective_Action_Detail_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Corrective_Action_Detail_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Corrective_Action_Detail_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Corrective_Action_Detail", x => x.Corrective_Action_Detail_ID);
                    table.ForeignKey(
                        name: "FK_Corrective_Action_Detail_Corrective_Action_Company_ID_Corrective_Action_ID",
                        columns: x => new { x.Company_ID, x.Corrective_Action_ID },
                        principalSchema: "Risk",
                        principalTable: "Corrective_Action",
                        principalColumns: new[] { "Company_ID", "Corrective_Action_ID" });
                    table.ForeignKey(
                        name: "FK_Corrective_Action_Detail_Risk_Review_Company_ID_Risk_Review_ID",
                        columns: x => new { x.Company_ID, x.Risk_Review_ID },
                        principalSchema: "Risk",
                        principalTable: "Risk_Review",
                        principalColumns: new[] { "Company_ID", "Risk_Review_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Corrective_Action_Company_ID_Incident_ID",
                schema: "Risk",
                table: "Corrective_Action",
                columns: new[] { "Company_ID", "Incident_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Corrective_Action_Company_ID_Risk_ID",
                schema: "Risk",
                table: "Corrective_Action",
                columns: new[] { "Company_ID", "Risk_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Corrective_Action_Owner_User_ID",
                schema: "Risk",
                table: "Corrective_Action",
                column: "Owner_User_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Corrective_Action_Project_Task_ID",
                schema: "Risk",
                table: "Corrective_Action",
                column: "Project_Task_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Corrective_Action_Detail_Company_ID_Corrective_Action_ID",
                schema: "Risk",
                table: "Corrective_Action_Detail",
                columns: new[] { "Company_ID", "Corrective_Action_ID" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Corrective_Action_Detail_Company_ID_Risk_Review_ID",
                schema: "Risk",
                table: "Corrective_Action_Detail",
                columns: new[] { "Company_ID", "Risk_Review_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Incident_Case_ID",
                schema: "Risk",
                table: "Incident",
                column: "Case_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Incident_Equipment_ID",
                schema: "Risk",
                table: "Incident",
                column: "Equipment_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Risk_Company_ID_Risk_Code",
                schema: "Risk",
                table: "Risk",
                columns: new[] { "Company_ID", "Risk_Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Risk_Owner_User_ID",
                schema: "Risk",
                table: "Risk",
                column: "Owner_User_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Risk_Assessment_Company_ID_Risk_ID",
                schema: "Risk",
                table: "Risk_Assessment",
                columns: new[] { "Company_ID", "Risk_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Risk_Incident_Company_ID_Incident_ID",
                schema: "Risk",
                table: "Risk_Incident",
                columns: new[] { "Company_ID", "Incident_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Risk_Incident_Company_ID_Risk_ID",
                schema: "Risk",
                table: "Risk_Incident",
                columns: new[] { "Company_ID", "Risk_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Risk_Link_Company_ID_Risk_ID",
                schema: "Risk",
                table: "Risk_Link",
                columns: new[] { "Company_ID", "Risk_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Risk_Link_Risk_Link_Source_Type_Risk_Link_Source_ID",
                schema: "Risk",
                table: "Risk_Link",
                columns: new[] { "Risk_Link_Source_Type", "Risk_Link_Source_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Risk_Review_Company_ID_Risk_Assessment_ID",
                schema: "Risk",
                table: "Risk_Review",
                columns: new[] { "Company_ID", "Risk_Assessment_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Risk_Review_Company_ID_Risk_ID",
                schema: "Risk",
                table: "Risk_Review",
                columns: new[] { "Company_ID", "Risk_ID" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Corrective_Action_Detail",
                schema: "Risk");

            migrationBuilder.DropTable(
                name: "Risk_Incident",
                schema: "Risk");

            migrationBuilder.DropTable(
                name: "Risk_Link",
                schema: "Risk");

            migrationBuilder.DropTable(
                name: "Corrective_Action",
                schema: "Risk");

            migrationBuilder.DropTable(
                name: "Risk_Review",
                schema: "Risk");

            migrationBuilder.DropTable(
                name: "Incident",
                schema: "Risk");

            migrationBuilder.DropTable(
                name: "Risk_Assessment",
                schema: "Risk");

            migrationBuilder.DropTable(
                name: "Risk",
                schema: "Risk");
        }
    }
}
