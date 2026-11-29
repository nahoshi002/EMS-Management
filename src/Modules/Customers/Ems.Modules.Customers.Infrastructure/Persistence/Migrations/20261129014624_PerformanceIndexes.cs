using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Customers.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PerformanceIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Customer_Care_Task_Company_ID_Customer_Care_Task_Status_Customer_Care_Task_Due_At",
                schema: "Customer",
                table: "Customer_Care_Task",
                columns: new[] { "Company_ID", "Customer_Care_Task_Status", "Customer_Care_Task_Due_At" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Customer_Care_Task_Company_ID_Customer_Care_Task_Status_Customer_Care_Task_Due_At",
                schema: "Customer",
                table: "Customer_Care_Task");
        }
    }
}
