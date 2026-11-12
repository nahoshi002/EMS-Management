using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Finance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PurchaseCommitments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Budget_Reservation_Company_ID_Budget_Reservation_Source_Type_Budget_Reservation_Source_ID",
                schema: "Finance",
                table: "Budget_Reservation");

            migrationBuilder.CreateIndex(
                name: "IX_Budget_Reservation_Company_ID_Budget_Reservation_Source_Type_Budget_Reservation_Source_ID_Budget_Line_ID",
                schema: "Finance",
                table: "Budget_Reservation",
                columns: new[] { "Company_ID", "Budget_Reservation_Source_Type", "Budget_Reservation_Source_ID", "Budget_Line_ID" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Budget_Reservation_Company_ID_Budget_Reservation_Source_Type_Budget_Reservation_Source_ID_Budget_Line_ID",
                schema: "Finance",
                table: "Budget_Reservation");

            migrationBuilder.CreateIndex(
                name: "IX_Budget_Reservation_Company_ID_Budget_Reservation_Source_Type_Budget_Reservation_Source_ID",
                schema: "Finance",
                table: "Budget_Reservation",
                columns: new[] { "Company_ID", "Budget_Reservation_Source_Type", "Budget_Reservation_Source_ID" },
                unique: true);
        }
    }
}
