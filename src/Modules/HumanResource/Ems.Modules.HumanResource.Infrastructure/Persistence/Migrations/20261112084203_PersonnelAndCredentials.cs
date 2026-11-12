using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.HumanResource.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PersonnelAndCredentials : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Credential_Type",
                schema: "Human_Resource",
                columns: table => new
                {
                    Credential_Type_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Credential_Type_Code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Credential_Type_Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Credential_Type_Expiry_Required = table.Column<bool>(type: "bit", nullable: false),
                    Credential_Type_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Credential_Type_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Credential_Type_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Credential_Type_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Credential_Type_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Credential_Type_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Credential_Type", x => x.Credential_Type_ID);
                    table.UniqueConstraint("AK_Credential_Type_Company_ID_Credential_Type_ID", x => new { x.Company_ID, x.Credential_Type_ID });
                });

            migrationBuilder.CreateTable(
                name: "Employee_Contract",
                schema: "Human_Resource",
                columns: table => new
                {
                    Employee_Contract_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Parent_Contract_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Employee_Contract_Number = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Employee_Contract_Type = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Employee_Contract_Effective_From = table.Column<DateOnly>(type: "date", nullable: false),
                    Employee_Contract_Effective_To = table.Column<DateOnly>(type: "date", nullable: true),
                    Document_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Employee_Contract_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Employee_Contract_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Employee_Contract_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Employee_Contract_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Employee_Contract_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Employee_Contract_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Employee_Contract", x => x.Employee_Contract_ID);
                    table.UniqueConstraint("AK_Employee_Contract_Company_ID_Employee_Contract_ID", x => new { x.Company_ID, x.Employee_Contract_ID });
                    table.ForeignKey(
                        name: "FK_Employee_Contract_Employee_Company_ID_Employee_ID",
                        columns: x => new { x.Company_ID, x.Employee_ID },
                        principalSchema: "Human_Resource",
                        principalTable: "Employee",
                        principalColumns: new[] { "Company_ID", "Employee_ID" });
                    table.ForeignKey(
                        name: "FK_Employee_Contract_Employee_Contract_Company_ID_Parent_Contract_ID",
                        columns: x => new { x.Company_ID, x.Parent_Contract_ID },
                        principalSchema: "Human_Resource",
                        principalTable: "Employee_Contract",
                        principalColumns: new[] { "Company_ID", "Employee_Contract_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Employee_Decision",
                schema: "Human_Resource",
                columns: table => new
                {
                    Employee_Decision_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_Decision_Type = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Employee_Decision_Number = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Employee_Decision_Effective_Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Document_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Employee_Decision_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Employee_Decision_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Employee_Decision_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Employee_Decision_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Employee_Decision_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Employee_Decision_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Employee_Decision", x => x.Employee_Decision_ID);
                    table.ForeignKey(
                        name: "FK_Employee_Decision_Employee_Company_ID_Employee_ID",
                        columns: x => new { x.Company_ID, x.Employee_ID },
                        principalSchema: "Human_Resource",
                        principalTable: "Employee",
                        principalColumns: new[] { "Company_ID", "Employee_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Employee_Evaluation",
                schema: "Human_Resource",
                columns: table => new
                {
                    Employee_Evaluation_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_Evaluation_Period = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Evaluator_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_Evaluation_Result = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Employee_Evaluation_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Employee_Evaluation_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Employee_Evaluation_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Employee_Evaluation_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Employee_Evaluation_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Employee_Evaluation_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Employee_Evaluation", x => x.Employee_Evaluation_ID);
                    table.ForeignKey(
                        name: "FK_Employee_Evaluation_Employee_Company_ID_Employee_ID",
                        columns: x => new { x.Company_ID, x.Employee_ID },
                        principalSchema: "Human_Resource",
                        principalTable: "Employee",
                        principalColumns: new[] { "Company_ID", "Employee_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Offboarding_Task",
                schema: "Human_Resource",
                columns: table => new
                {
                    Offboarding_Task_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Owner_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Offboarding_Task_Type = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Offboarding_Task_Due_Date = table.Column<DateOnly>(type: "date", nullable: true),
                    Offboarding_Task_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Evidence_Document_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Offboarding_Task_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Offboarding_Task_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Offboarding_Task_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Offboarding_Task_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Offboarding_Task_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Offboarding_Task", x => x.Offboarding_Task_ID);
                    table.ForeignKey(
                        name: "FK_Offboarding_Task_Employee_Company_ID_Employee_ID",
                        columns: x => new { x.Company_ID, x.Employee_ID },
                        principalSchema: "Human_Resource",
                        principalTable: "Employee",
                        principalColumns: new[] { "Company_ID", "Employee_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Employee_Credential",
                schema: "Human_Resource",
                columns: table => new
                {
                    Employee_Credential_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Credential_Type_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_Credential_Number = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Employee_Credential_Issuer = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Employee_Credential_Valid_From = table.Column<DateOnly>(type: "date", nullable: false),
                    Employee_Credential_Valid_To = table.Column<DateOnly>(type: "date", nullable: true),
                    Employee_Credential_No_Expiry = table.Column<bool>(type: "bit", nullable: false),
                    Employee_Credential_Verification_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Document_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Employee_Credential_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Employee_Credential_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Employee_Credential_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Employee_Credential_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Employee_Credential_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Employee_Credential", x => x.Employee_Credential_ID);
                    table.UniqueConstraint("AK_Employee_Credential_Company_ID_Employee_Credential_ID", x => new { x.Company_ID, x.Employee_Credential_ID });
                    table.ForeignKey(
                        name: "FK_Employee_Credential_Credential_Type_Company_ID_Credential_Type_ID",
                        columns: x => new { x.Company_ID, x.Credential_Type_ID },
                        principalSchema: "Human_Resource",
                        principalTable: "Credential_Type",
                        principalColumns: new[] { "Company_ID", "Credential_Type_ID" });
                    table.ForeignKey(
                        name: "FK_Employee_Credential_Employee_Company_ID_Employee_ID",
                        columns: x => new { x.Company_ID, x.Employee_ID },
                        principalSchema: "Human_Resource",
                        principalTable: "Employee",
                        principalColumns: new[] { "Company_ID", "Employee_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Position_Requirement",
                schema: "Human_Resource",
                columns: table => new
                {
                    Position_Requirement_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Position_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Credential_Type_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Position_Requirement_Version_Number = table.Column<int>(type: "int", nullable: false),
                    Position_Requirement_Effective_From = table.Column<DateOnly>(type: "date", nullable: false),
                    Position_Requirement_Effective_To = table.Column<DateOnly>(type: "date", nullable: true),
                    Position_Requirement_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Position_Requirement_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Position_Requirement_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Position_Requirement_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Position_Requirement_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Position_Requirement", x => x.Position_Requirement_ID);
                    table.ForeignKey(
                        name: "FK_Position_Requirement_Credential_Type_Company_ID_Credential_Type_ID",
                        columns: x => new { x.Company_ID, x.Credential_Type_ID },
                        principalSchema: "Human_Resource",
                        principalTable: "Credential_Type",
                        principalColumns: new[] { "Company_ID", "Credential_Type_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Employee_Credential_Renewal",
                schema: "Human_Resource",
                columns: table => new
                {
                    Employee_Credential_Renewal_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Previous_Credential_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Renewed_Credential_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_Credential_Renewal_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Employee_Credential_Renewal_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Employee_Credential_Renewal_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Employee_Credential_Renewal_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Employee_Credential_Renewal_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Employee_Credential_Renewal", x => x.Employee_Credential_Renewal_ID);
                    table.ForeignKey(
                        name: "FK_Employee_Credential_Renewal_Employee_Credential_Company_ID_Previous_Credential_ID",
                        columns: x => new { x.Company_ID, x.Previous_Credential_ID },
                        principalSchema: "Human_Resource",
                        principalTable: "Employee_Credential",
                        principalColumns: new[] { "Company_ID", "Employee_Credential_ID" });
                    table.ForeignKey(
                        name: "FK_Employee_Credential_Renewal_Employee_Credential_Company_ID_Renewed_Credential_ID",
                        columns: x => new { x.Company_ID, x.Renewed_Credential_ID },
                        principalSchema: "Human_Resource",
                        principalTable: "Employee_Credential",
                        principalColumns: new[] { "Company_ID", "Employee_Credential_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Employee_Credential_Verification",
                schema: "Human_Resource",
                columns: table => new
                {
                    Employee_Credential_Verification_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_Credential_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Verifier_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_Credential_Verification_Conclusion = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Employee_Credential_Verification_Basis = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Employee_Credential_Verification_Verified_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Employee_Credential_Verification_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Employee_Credential_Verification_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Employee_Credential_Verification_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Employee_Credential_Verification_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Employee_Credential_Verification_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Employee_Credential_Verification", x => x.Employee_Credential_Verification_ID);
                    table.ForeignKey(
                        name: "FK_Employee_Credential_Verification_Employee_Credential_Company_ID_Employee_Credential_ID",
                        columns: x => new { x.Company_ID, x.Employee_Credential_ID },
                        principalSchema: "Human_Resource",
                        principalTable: "Employee_Credential",
                        principalColumns: new[] { "Company_ID", "Employee_Credential_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Credential_Type_Company_ID_Credential_Type_Code",
                schema: "Human_Resource",
                table: "Credential_Type",
                columns: new[] { "Company_ID", "Credential_Type_Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Employee_Contract_Company_ID_Employee_ID",
                schema: "Human_Resource",
                table: "Employee_Contract",
                columns: new[] { "Company_ID", "Employee_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Employee_Contract_Company_ID_Parent_Contract_ID",
                schema: "Human_Resource",
                table: "Employee_Contract",
                columns: new[] { "Company_ID", "Parent_Contract_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Employee_Contract_Document_ID",
                schema: "Human_Resource",
                table: "Employee_Contract",
                column: "Document_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Employee_Credential_Company_ID_Credential_Type_ID",
                schema: "Human_Resource",
                table: "Employee_Credential",
                columns: new[] { "Company_ID", "Credential_Type_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Employee_Credential_Company_ID_Employee_ID",
                schema: "Human_Resource",
                table: "Employee_Credential",
                columns: new[] { "Company_ID", "Employee_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Employee_Credential_Document_ID",
                schema: "Human_Resource",
                table: "Employee_Credential",
                column: "Document_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Employee_Credential_Employee_Credential_Valid_To",
                schema: "Human_Resource",
                table: "Employee_Credential",
                column: "Employee_Credential_Valid_To");

            migrationBuilder.CreateIndex(
                name: "IX_Employee_Credential_Employee_ID_Credential_Type_ID",
                schema: "Human_Resource",
                table: "Employee_Credential",
                columns: new[] { "Employee_ID", "Credential_Type_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Employee_Credential_Renewal_Company_ID_Previous_Credential_ID",
                schema: "Human_Resource",
                table: "Employee_Credential_Renewal",
                columns: new[] { "Company_ID", "Previous_Credential_ID" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Employee_Credential_Renewal_Company_ID_Renewed_Credential_ID",
                schema: "Human_Resource",
                table: "Employee_Credential_Renewal",
                columns: new[] { "Company_ID", "Renewed_Credential_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Employee_Credential_Verification_Company_ID_Employee_Credential_ID",
                schema: "Human_Resource",
                table: "Employee_Credential_Verification",
                columns: new[] { "Company_ID", "Employee_Credential_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Employee_Credential_Verification_Verifier_User_ID",
                schema: "Human_Resource",
                table: "Employee_Credential_Verification",
                column: "Verifier_User_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Employee_Decision_Company_ID_Employee_ID",
                schema: "Human_Resource",
                table: "Employee_Decision",
                columns: new[] { "Company_ID", "Employee_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Employee_Decision_Document_ID",
                schema: "Human_Resource",
                table: "Employee_Decision",
                column: "Document_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Employee_Evaluation_Company_ID_Employee_ID",
                schema: "Human_Resource",
                table: "Employee_Evaluation",
                columns: new[] { "Company_ID", "Employee_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Employee_Evaluation_Employee_ID_Employee_Evaluation_Period",
                schema: "Human_Resource",
                table: "Employee_Evaluation",
                columns: new[] { "Employee_ID", "Employee_Evaluation_Period" });

            migrationBuilder.CreateIndex(
                name: "IX_Employee_Evaluation_Evaluator_User_ID",
                schema: "Human_Resource",
                table: "Employee_Evaluation",
                column: "Evaluator_User_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Offboarding_Task_Company_ID_Employee_ID",
                schema: "Human_Resource",
                table: "Offboarding_Task",
                columns: new[] { "Company_ID", "Employee_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Offboarding_Task_Evidence_Document_ID",
                schema: "Human_Resource",
                table: "Offboarding_Task",
                column: "Evidence_Document_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Offboarding_Task_Owner_User_ID",
                schema: "Human_Resource",
                table: "Offboarding_Task",
                column: "Owner_User_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Position_Requirement_Company_ID_Credential_Type_ID",
                schema: "Human_Resource",
                table: "Position_Requirement",
                columns: new[] { "Company_ID", "Credential_Type_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Position_Requirement_Company_ID_Position_ID_Credential_Type_ID_Position_Requirement_Version_Number",
                schema: "Human_Resource",
                table: "Position_Requirement",
                columns: new[] { "Company_ID", "Position_ID", "Credential_Type_ID", "Position_Requirement_Version_Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Position_Requirement_Position_ID",
                schema: "Human_Resource",
                table: "Position_Requirement",
                column: "Position_ID");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Employee_Contract",
                schema: "Human_Resource");

            migrationBuilder.DropTable(
                name: "Employee_Credential_Renewal",
                schema: "Human_Resource");

            migrationBuilder.DropTable(
                name: "Employee_Credential_Verification",
                schema: "Human_Resource");

            migrationBuilder.DropTable(
                name: "Employee_Decision",
                schema: "Human_Resource");

            migrationBuilder.DropTable(
                name: "Employee_Evaluation",
                schema: "Human_Resource");

            migrationBuilder.DropTable(
                name: "Offboarding_Task",
                schema: "Human_Resource");

            migrationBuilder.DropTable(
                name: "Position_Requirement",
                schema: "Human_Resource");

            migrationBuilder.DropTable(
                name: "Employee_Credential",
                schema: "Human_Resource");

            migrationBuilder.DropTable(
                name: "Credential_Type",
                schema: "Human_Resource");
        }
    }
}
