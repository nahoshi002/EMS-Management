using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Projects.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AlignExtensionTypes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Project_Labor_Rate_Position_ID_Project_Labor_Rate_Effective_From",
                schema: "Project",
                table: "Project_Labor_Rate");

            migrationBuilder.AlterColumn<decimal>(
                name: "Project_Labor_Rate_Hourly_Rate",
                schema: "Project",
                table: "Project_Labor_Rate",
                type: "decimal(19,4)",
                precision: 19,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,2)",
                oldPrecision: 18,
                oldScale: 2);

            migrationBuilder.AlterColumn<string>(
                name: "Project_Labor_Rate_Currency_Code",
                schema: "Project",
                table: "Project_Labor_Rate",
                type: "char(3)",
                unicode: false,
                fixedLength: true,
                maxLength: 3,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(3)",
                oldMaxLength: 3);

            migrationBuilder.AlterColumn<string>(
                name: "Project_Baseline_Currency_Code",
                schema: "Project",
                table: "Project_Baseline",
                type: "char(3)",
                unicode: false,
                fixedLength: true,
                maxLength: 3,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(3)",
                oldMaxLength: 3,
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "Project_Baseline_Budget_Amount",
                schema: "Project",
                table: "Project_Baseline",
                type: "decimal(19,4)",
                precision: 19,
                scale: 4,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,2)",
                oldPrecision: 18,
                oldScale: 2,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Project_Labor_Rate_Company_ID_Position_ID_Project_Labor_Rate_Effective_From",
                schema: "Project",
                table: "Project_Labor_Rate",
                columns: new[] { "Company_ID", "Position_ID", "Project_Labor_Rate_Effective_From" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Project_Labor_Rate_Company_ID_Position_ID_Project_Labor_Rate_Effective_From",
                schema: "Project",
                table: "Project_Labor_Rate");

            migrationBuilder.AlterColumn<decimal>(
                name: "Project_Labor_Rate_Hourly_Rate",
                schema: "Project",
                table: "Project_Labor_Rate",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(19,4)",
                oldPrecision: 19,
                oldScale: 4);

            migrationBuilder.AlterColumn<string>(
                name: "Project_Labor_Rate_Currency_Code",
                schema: "Project",
                table: "Project_Labor_Rate",
                type: "nvarchar(3)",
                maxLength: 3,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "char(3)",
                oldUnicode: false,
                oldFixedLength: true,
                oldMaxLength: 3);

            migrationBuilder.AlterColumn<string>(
                name: "Project_Baseline_Currency_Code",
                schema: "Project",
                table: "Project_Baseline",
                type: "nvarchar(3)",
                maxLength: 3,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "char(3)",
                oldUnicode: false,
                oldFixedLength: true,
                oldMaxLength: 3,
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "Project_Baseline_Budget_Amount",
                schema: "Project",
                table: "Project_Baseline",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "decimal(19,4)",
                oldPrecision: 19,
                oldScale: 4,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Project_Labor_Rate_Position_ID_Project_Labor_Rate_Effective_From",
                schema: "Project",
                table: "Project_Labor_Rate",
                columns: new[] { "Position_ID", "Project_Labor_Rate_Effective_From" });
        }
    }
}
