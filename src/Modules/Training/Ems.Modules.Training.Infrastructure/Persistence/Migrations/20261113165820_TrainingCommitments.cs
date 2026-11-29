using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Training.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TrainingCommitments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Training_Commitment",
                schema: "Training",
                columns: table => new
                {
                    Training_Commitment_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Training_Enrollment_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Training_Commitment_Service_Months = table.Column<int>(type: "int", nullable: false),
                    Training_Commitment_Amount = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    Training_Commitment_Currency_Code = table.Column<string>(type: "char(3)", unicode: false, fixedLength: true, maxLength: 3, nullable: false),
                    Training_Commitment_Start_Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Training_Commitment_End_Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Signed_Document_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Training_Commitment_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Training_Commitment_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Training_Commitment_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Training_Commitment_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Training_Commitment_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Training_Commitment_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Training_Commitment", x => x.Training_Commitment_ID);
                    table.UniqueConstraint("AK_Training_Commitment_Company_ID_Training_Commitment_ID", x => new { x.Company_ID, x.Training_Commitment_ID });
                    table.ForeignKey(
                        name: "FK_Training_Commitment_Training_Enrollment_Company_ID_Training_Enrollment_ID",
                        columns: x => new { x.Company_ID, x.Training_Enrollment_ID },
                        principalSchema: "Training",
                        principalTable: "Training_Enrollment",
                        principalColumns: new[] { "Company_ID", "Training_Enrollment_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Training_Repayment",
                schema: "Training",
                columns: table => new
                {
                    Training_Repayment_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Training_Commitment_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Training_Repayment_Basis_Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Training_Repayment_Calculated_Amount = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    Training_Repayment_Amount = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    Training_Repayment_Currency_Code = table.Column<string>(type: "char(3)", unicode: false, fixedLength: true, maxLength: 3, nullable: false),
                    Training_Repayment_Note = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Training_Repayment_Collected_On = table.Column<DateOnly>(type: "date", nullable: true),
                    Evidence_Document_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Training_Repayment_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Training_Repayment_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Training_Repayment_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Training_Repayment_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Training_Repayment_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Training_Repayment_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Training_Repayment", x => x.Training_Repayment_ID);
                    table.ForeignKey(
                        name: "FK_Training_Repayment_Training_Commitment_Company_ID_Training_Commitment_ID",
                        columns: x => new { x.Company_ID, x.Training_Commitment_ID },
                        principalSchema: "Training",
                        principalTable: "Training_Commitment",
                        principalColumns: new[] { "Company_ID", "Training_Commitment_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Training_Commitment_Company_ID_Training_Enrollment_ID",
                schema: "Training",
                table: "Training_Commitment",
                columns: new[] { "Company_ID", "Training_Enrollment_ID" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Training_Commitment_Signed_Document_ID",
                schema: "Training",
                table: "Training_Commitment",
                column: "Signed_Document_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Training_Repayment_Company_ID_Training_Commitment_ID",
                schema: "Training",
                table: "Training_Repayment",
                columns: new[] { "Company_ID", "Training_Commitment_ID" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Training_Repayment_Evidence_Document_ID",
                schema: "Training",
                table: "Training_Repayment",
                column: "Evidence_Document_ID");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Training_Repayment",
                schema: "Training");

            migrationBuilder.DropTable(
                name: "Training_Commitment",
                schema: "Training");
        }
    }
}
