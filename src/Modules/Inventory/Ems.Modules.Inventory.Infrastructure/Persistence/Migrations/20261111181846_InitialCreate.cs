using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Inventory.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "Inventory");

            migrationBuilder.CreateTable(
                name: "Item",
                schema: "Inventory",
                columns: table => new
                {
                    Item_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Item_Code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Item_Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Item_Base_Unit = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Item_Tracking_Type = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Item_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Item_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Item_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Item_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Item_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Item_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Item", x => x.Item_ID);
                    table.UniqueConstraint("AK_Item_Company_ID_Item_ID", x => new { x.Company_ID, x.Item_ID });
                });

            migrationBuilder.CreateTable(
                name: "Warehouse",
                schema: "Inventory",
                columns: table => new
                {
                    Warehouse_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Department_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Warehouse_Code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Warehouse_Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Warehouse_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Warehouse_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Warehouse_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Warehouse_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Warehouse_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Warehouse_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Warehouse", x => x.Warehouse_ID);
                    table.UniqueConstraint("AK_Warehouse_Company_ID_Warehouse_ID", x => new { x.Company_ID, x.Warehouse_ID });
                });

            migrationBuilder.CreateTable(
                name: "Item_Unit_Conversion",
                schema: "Inventory",
                columns: table => new
                {
                    Item_Unit_Conversion_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Item_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Item_Unit_Conversion_Unit = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Item_Unit_Conversion_Factor = table.Column<decimal>(type: "decimal(18,6)", precision: 18, scale: 6, nullable: false),
                    Item_Unit_Conversion_Effective_From = table.Column<DateOnly>(type: "date", nullable: false),
                    Item_Unit_Conversion_Effective_To = table.Column<DateOnly>(type: "date", nullable: true),
                    Item_Unit_Conversion_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Item_Unit_Conversion_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Item_Unit_Conversion_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Item_Unit_Conversion_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Item_Unit_Conversion_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Item_Unit_Conversion", x => x.Item_Unit_Conversion_ID);
                    table.ForeignKey(
                        name: "FK_Item_Unit_Conversion_Item_Company_ID_Item_ID",
                        columns: x => new { x.Company_ID, x.Item_ID },
                        principalSchema: "Inventory",
                        principalTable: "Item",
                        principalColumns: new[] { "Company_ID", "Item_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Stock_Lot",
                schema: "Inventory",
                columns: table => new
                {
                    Stock_Lot_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Item_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Stock_Lot_Number = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Stock_Lot_Expiry_Date = table.Column<DateOnly>(type: "date", nullable: true),
                    Stock_Lot_Quality_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Stock_Lot_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Stock_Lot_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Stock_Lot_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Stock_Lot_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Stock_Lot_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Stock_Lot", x => x.Stock_Lot_ID);
                    table.UniqueConstraint("AK_Stock_Lot_Company_ID_Stock_Lot_ID", x => new { x.Company_ID, x.Stock_Lot_ID });
                    table.ForeignKey(
                        name: "FK_Stock_Lot_Item_Company_ID_Item_ID",
                        columns: x => new { x.Company_ID, x.Item_ID },
                        principalSchema: "Inventory",
                        principalTable: "Item",
                        principalColumns: new[] { "Company_ID", "Item_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Item_Warehouse_Setting",
                schema: "Inventory",
                columns: table => new
                {
                    Item_Warehouse_Setting_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Item_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Warehouse_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Item_Warehouse_Setting_Min_Quantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
                    Item_Warehouse_Setting_Near_Expiry_Days = table.Column<int>(type: "int", nullable: true),
                    Item_Warehouse_Setting_Slow_Moving_Days = table.Column<int>(type: "int", nullable: true),
                    Item_Warehouse_Setting_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Item_Warehouse_Setting_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Item_Warehouse_Setting_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Item_Warehouse_Setting_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Item_Warehouse_Setting_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Item_Warehouse_Setting", x => x.Item_Warehouse_Setting_ID);
                    table.ForeignKey(
                        name: "FK_Item_Warehouse_Setting_Item_Company_ID_Item_ID",
                        columns: x => new { x.Company_ID, x.Item_ID },
                        principalSchema: "Inventory",
                        principalTable: "Item",
                        principalColumns: new[] { "Company_ID", "Item_ID" });
                    table.ForeignKey(
                        name: "FK_Item_Warehouse_Setting_Warehouse_Company_ID_Warehouse_ID",
                        columns: x => new { x.Company_ID, x.Warehouse_ID },
                        principalSchema: "Inventory",
                        principalTable: "Warehouse",
                        principalColumns: new[] { "Company_ID", "Warehouse_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Stock_Count",
                schema: "Inventory",
                columns: table => new
                {
                    Stock_Count_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Warehouse_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Stock_Count_Number = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Stock_Count_Count_Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Stock_Count_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Result_Document_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Stock_Count_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Stock_Count_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Stock_Count_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Stock_Count_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Stock_Count_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Stock_Count", x => x.Stock_Count_ID);
                    table.UniqueConstraint("AK_Stock_Count_Company_ID_Stock_Count_ID", x => new { x.Company_ID, x.Stock_Count_ID });
                    table.ForeignKey(
                        name: "FK_Stock_Count_Warehouse_Company_ID_Warehouse_ID",
                        columns: x => new { x.Company_ID, x.Warehouse_ID },
                        principalSchema: "Inventory",
                        principalTable: "Warehouse",
                        principalColumns: new[] { "Company_ID", "Warehouse_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Stock_Movement",
                schema: "Inventory",
                columns: table => new
                {
                    Stock_Movement_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Warehouse_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Destination_Warehouse_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Stock_Movement_Type = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Stock_Movement_Number = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Stock_Movement_Occurred_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Stock_Movement_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Stock_Movement_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Stock_Movement_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Stock_Movement_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Stock_Movement_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Stock_Movement_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Stock_Movement", x => x.Stock_Movement_ID);
                    table.UniqueConstraint("AK_Stock_Movement_Company_ID_Stock_Movement_ID", x => new { x.Company_ID, x.Stock_Movement_ID });
                    table.ForeignKey(
                        name: "FK_Stock_Movement_Warehouse_Company_ID_Destination_Warehouse_ID",
                        columns: x => new { x.Company_ID, x.Destination_Warehouse_ID },
                        principalSchema: "Inventory",
                        principalTable: "Warehouse",
                        principalColumns: new[] { "Company_ID", "Warehouse_ID" });
                    table.ForeignKey(
                        name: "FK_Stock_Movement_Warehouse_Company_ID_Warehouse_ID",
                        columns: x => new { x.Company_ID, x.Warehouse_ID },
                        principalSchema: "Inventory",
                        principalTable: "Warehouse",
                        principalColumns: new[] { "Company_ID", "Warehouse_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Stock_Balance",
                schema: "Inventory",
                columns: table => new
                {
                    Stock_Balance_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Warehouse_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Item_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Stock_Lot_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Stock_Balance_Physical_Quantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    Stock_Balance_Reserved_Quantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    Stock_Balance_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Stock_Balance_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Stock_Balance_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Stock_Balance_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Stock_Balance_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Stock_Balance", x => x.Stock_Balance_ID);
                    table.ForeignKey(
                        name: "FK_Stock_Balance_Item_Company_ID_Item_ID",
                        columns: x => new { x.Company_ID, x.Item_ID },
                        principalSchema: "Inventory",
                        principalTable: "Item",
                        principalColumns: new[] { "Company_ID", "Item_ID" });
                    table.ForeignKey(
                        name: "FK_Stock_Balance_Stock_Lot_Company_ID_Stock_Lot_ID",
                        columns: x => new { x.Company_ID, x.Stock_Lot_ID },
                        principalSchema: "Inventory",
                        principalTable: "Stock_Lot",
                        principalColumns: new[] { "Company_ID", "Stock_Lot_ID" });
                    table.ForeignKey(
                        name: "FK_Stock_Balance_Warehouse_Company_ID_Warehouse_ID",
                        columns: x => new { x.Company_ID, x.Warehouse_ID },
                        principalSchema: "Inventory",
                        principalTable: "Warehouse",
                        principalColumns: new[] { "Company_ID", "Warehouse_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Stock_Reservation",
                schema: "Inventory",
                columns: table => new
                {
                    Stock_Reservation_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Warehouse_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Item_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Stock_Lot_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Stock_Reservation_Quantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    Stock_Reservation_Source_Type = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Stock_Reservation_Source_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Stock_Reservation_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Stock_Reservation_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Stock_Reservation_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Stock_Reservation_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Stock_Reservation_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Stock_Reservation_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Stock_Reservation", x => x.Stock_Reservation_ID);
                    table.ForeignKey(
                        name: "FK_Stock_Reservation_Item_Company_ID_Item_ID",
                        columns: x => new { x.Company_ID, x.Item_ID },
                        principalSchema: "Inventory",
                        principalTable: "Item",
                        principalColumns: new[] { "Company_ID", "Item_ID" });
                    table.ForeignKey(
                        name: "FK_Stock_Reservation_Stock_Lot_Company_ID_Stock_Lot_ID",
                        columns: x => new { x.Company_ID, x.Stock_Lot_ID },
                        principalSchema: "Inventory",
                        principalTable: "Stock_Lot",
                        principalColumns: new[] { "Company_ID", "Stock_Lot_ID" });
                    table.ForeignKey(
                        name: "FK_Stock_Reservation_Warehouse_Company_ID_Warehouse_ID",
                        columns: x => new { x.Company_ID, x.Warehouse_ID },
                        principalSchema: "Inventory",
                        principalTable: "Warehouse",
                        principalColumns: new[] { "Company_ID", "Warehouse_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Stock_Count_Line",
                schema: "Inventory",
                columns: table => new
                {
                    Stock_Count_Line_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Stock_Count_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Item_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Stock_Lot_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Stock_Count_Line_System_Quantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    Stock_Count_Line_Counted_Quantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
                    Stock_Count_Line_Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Stock_Count_Line_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Stock_Count_Line_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Stock_Count_Line_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Stock_Count_Line_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Stock_Count_Line_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Stock_Count_Line", x => x.Stock_Count_Line_ID);
                    table.ForeignKey(
                        name: "FK_Stock_Count_Line_Item_Company_ID_Item_ID",
                        columns: x => new { x.Company_ID, x.Item_ID },
                        principalSchema: "Inventory",
                        principalTable: "Item",
                        principalColumns: new[] { "Company_ID", "Item_ID" });
                    table.ForeignKey(
                        name: "FK_Stock_Count_Line_Stock_Count_Company_ID_Stock_Count_ID",
                        columns: x => new { x.Company_ID, x.Stock_Count_ID },
                        principalSchema: "Inventory",
                        principalTable: "Stock_Count",
                        principalColumns: new[] { "Company_ID", "Stock_Count_ID" });
                    table.ForeignKey(
                        name: "FK_Stock_Count_Line_Stock_Lot_Company_ID_Stock_Lot_ID",
                        columns: x => new { x.Company_ID, x.Stock_Lot_ID },
                        principalSchema: "Inventory",
                        principalTable: "Stock_Lot",
                        principalColumns: new[] { "Company_ID", "Stock_Lot_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Stock_Movement_Line",
                schema: "Inventory",
                columns: table => new
                {
                    Stock_Movement_Line_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Stock_Movement_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Item_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Stock_Lot_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Stock_Movement_Line_Quantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    Stock_Movement_Line_Unit_Price = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: true),
                    Stock_Movement_Line_Source_Line_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Stock_Movement_Line_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Stock_Movement_Line_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Stock_Movement_Line_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Stock_Movement_Line_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Stock_Movement_Line_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Stock_Movement_Line", x => x.Stock_Movement_Line_ID);
                    table.ForeignKey(
                        name: "FK_Stock_Movement_Line_Item_Company_ID_Item_ID",
                        columns: x => new { x.Company_ID, x.Item_ID },
                        principalSchema: "Inventory",
                        principalTable: "Item",
                        principalColumns: new[] { "Company_ID", "Item_ID" });
                    table.ForeignKey(
                        name: "FK_Stock_Movement_Line_Stock_Lot_Company_ID_Stock_Lot_ID",
                        columns: x => new { x.Company_ID, x.Stock_Lot_ID },
                        principalSchema: "Inventory",
                        principalTable: "Stock_Lot",
                        principalColumns: new[] { "Company_ID", "Stock_Lot_ID" });
                    table.ForeignKey(
                        name: "FK_Stock_Movement_Line_Stock_Movement_Company_ID_Stock_Movement_ID",
                        columns: x => new { x.Company_ID, x.Stock_Movement_ID },
                        principalSchema: "Inventory",
                        principalTable: "Stock_Movement",
                        principalColumns: new[] { "Company_ID", "Stock_Movement_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Item_Company_ID_Item_Code",
                schema: "Inventory",
                table: "Item",
                columns: new[] { "Company_ID", "Item_Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Item_Unit_Conversion_Company_ID_Item_ID",
                schema: "Inventory",
                table: "Item_Unit_Conversion",
                columns: new[] { "Company_ID", "Item_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Item_Warehouse_Setting_Company_ID_Item_ID_Warehouse_ID",
                schema: "Inventory",
                table: "Item_Warehouse_Setting",
                columns: new[] { "Company_ID", "Item_ID", "Warehouse_ID" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Item_Warehouse_Setting_Company_ID_Warehouse_ID",
                schema: "Inventory",
                table: "Item_Warehouse_Setting",
                columns: new[] { "Company_ID", "Warehouse_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Stock_Balance_Company_ID_Item_ID",
                schema: "Inventory",
                table: "Stock_Balance",
                columns: new[] { "Company_ID", "Item_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Stock_Balance_Company_ID_Stock_Lot_ID",
                schema: "Inventory",
                table: "Stock_Balance",
                columns: new[] { "Company_ID", "Stock_Lot_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Stock_Balance_Company_ID_Warehouse_ID_Item_ID_Stock_Lot_ID",
                schema: "Inventory",
                table: "Stock_Balance",
                columns: new[] { "Company_ID", "Warehouse_ID", "Item_ID", "Stock_Lot_ID" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Stock_Count_Company_ID_Stock_Count_Number",
                schema: "Inventory",
                table: "Stock_Count",
                columns: new[] { "Company_ID", "Stock_Count_Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Stock_Count_Company_ID_Warehouse_ID",
                schema: "Inventory",
                table: "Stock_Count",
                columns: new[] { "Company_ID", "Warehouse_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Stock_Count_Result_Document_ID",
                schema: "Inventory",
                table: "Stock_Count",
                column: "Result_Document_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Stock_Count_Line_Company_ID_Item_ID",
                schema: "Inventory",
                table: "Stock_Count_Line",
                columns: new[] { "Company_ID", "Item_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Stock_Count_Line_Company_ID_Stock_Count_ID",
                schema: "Inventory",
                table: "Stock_Count_Line",
                columns: new[] { "Company_ID", "Stock_Count_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Stock_Count_Line_Company_ID_Stock_Lot_ID",
                schema: "Inventory",
                table: "Stock_Count_Line",
                columns: new[] { "Company_ID", "Stock_Lot_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Stock_Lot_Company_ID_Item_ID_Stock_Lot_Number",
                schema: "Inventory",
                table: "Stock_Lot",
                columns: new[] { "Company_ID", "Item_ID", "Stock_Lot_Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Stock_Movement_Company_ID_Destination_Warehouse_ID",
                schema: "Inventory",
                table: "Stock_Movement",
                columns: new[] { "Company_ID", "Destination_Warehouse_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Stock_Movement_Company_ID_Stock_Movement_Number",
                schema: "Inventory",
                table: "Stock_Movement",
                columns: new[] { "Company_ID", "Stock_Movement_Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Stock_Movement_Company_ID_Warehouse_ID",
                schema: "Inventory",
                table: "Stock_Movement",
                columns: new[] { "Company_ID", "Warehouse_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Stock_Movement_Line_Company_ID_Item_ID",
                schema: "Inventory",
                table: "Stock_Movement_Line",
                columns: new[] { "Company_ID", "Item_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Stock_Movement_Line_Company_ID_Stock_Lot_ID",
                schema: "Inventory",
                table: "Stock_Movement_Line",
                columns: new[] { "Company_ID", "Stock_Lot_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Stock_Movement_Line_Company_ID_Stock_Movement_ID",
                schema: "Inventory",
                table: "Stock_Movement_Line",
                columns: new[] { "Company_ID", "Stock_Movement_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Stock_Movement_Line_Stock_Movement_Line_Source_Line_ID",
                schema: "Inventory",
                table: "Stock_Movement_Line",
                column: "Stock_Movement_Line_Source_Line_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Stock_Reservation_Company_ID_Item_ID",
                schema: "Inventory",
                table: "Stock_Reservation",
                columns: new[] { "Company_ID", "Item_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Stock_Reservation_Company_ID_Stock_Lot_ID",
                schema: "Inventory",
                table: "Stock_Reservation",
                columns: new[] { "Company_ID", "Stock_Lot_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Stock_Reservation_Company_ID_Warehouse_ID",
                schema: "Inventory",
                table: "Stock_Reservation",
                columns: new[] { "Company_ID", "Warehouse_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Stock_Reservation_Stock_Reservation_Source_Type_Stock_Reservation_Source_ID",
                schema: "Inventory",
                table: "Stock_Reservation",
                columns: new[] { "Stock_Reservation_Source_Type", "Stock_Reservation_Source_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Warehouse_Company_ID_Warehouse_Code",
                schema: "Inventory",
                table: "Warehouse",
                columns: new[] { "Company_ID", "Warehouse_Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Warehouse_Department_ID",
                schema: "Inventory",
                table: "Warehouse",
                column: "Department_ID");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Item_Unit_Conversion",
                schema: "Inventory");

            migrationBuilder.DropTable(
                name: "Item_Warehouse_Setting",
                schema: "Inventory");

            migrationBuilder.DropTable(
                name: "Stock_Balance",
                schema: "Inventory");

            migrationBuilder.DropTable(
                name: "Stock_Count_Line",
                schema: "Inventory");

            migrationBuilder.DropTable(
                name: "Stock_Movement_Line",
                schema: "Inventory");

            migrationBuilder.DropTable(
                name: "Stock_Reservation",
                schema: "Inventory");

            migrationBuilder.DropTable(
                name: "Stock_Count",
                schema: "Inventory");

            migrationBuilder.DropTable(
                name: "Stock_Movement",
                schema: "Inventory");

            migrationBuilder.DropTable(
                name: "Stock_Lot",
                schema: "Inventory");

            migrationBuilder.DropTable(
                name: "Warehouse",
                schema: "Inventory");

            migrationBuilder.DropTable(
                name: "Item",
                schema: "Inventory");
        }
    }
}
