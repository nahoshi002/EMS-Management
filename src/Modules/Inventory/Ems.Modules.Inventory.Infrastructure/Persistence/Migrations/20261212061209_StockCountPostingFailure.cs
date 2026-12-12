using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Inventory.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class StockCountPostingFailure : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Stock_Count_Posting_Error",
                schema: "Inventory",
                columns: table => new
                {
                    Stock_Count_Posting_Error_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Stock_Count_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Stock_Count_Posting_Error_Code = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Stock_Count_Posting_Error_Message = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Stock_Count_Posting_Error_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Stock_Count_Posting_Error_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Stock_Count_Posting_Error_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Stock_Count_Posting_Error_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Stock_Count_Posting_Error_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Stock_Count_Posting_Error", x => x.Stock_Count_Posting_Error_ID);
                    table.ForeignKey(
                        name: "FK_Stock_Count_Posting_Error_Stock_Count_Company_ID_Stock_Count_ID",
                        columns: x => new { x.Company_ID, x.Stock_Count_ID },
                        principalSchema: "Inventory",
                        principalTable: "Stock_Count",
                        principalColumns: new[] { "Company_ID", "Stock_Count_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Stock_Count_Posting_Error_Company_ID_Stock_Count_ID",
                schema: "Inventory",
                table: "Stock_Count_Posting_Error",
                columns: new[] { "Company_ID", "Stock_Count_ID" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Stock_Count_Posting_Error",
                schema: "Inventory");
        }
    }
}
