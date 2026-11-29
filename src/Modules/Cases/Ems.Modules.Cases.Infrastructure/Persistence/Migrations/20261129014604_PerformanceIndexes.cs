using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Cases.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PerformanceIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Case_Company_ID_Case_Status",
                schema: "Service",
                table: "Case",
                columns: new[] { "Company_ID", "Case_Status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Case_Company_ID_Case_Status",
                schema: "Service",
                table: "Case");
        }
    }
}
