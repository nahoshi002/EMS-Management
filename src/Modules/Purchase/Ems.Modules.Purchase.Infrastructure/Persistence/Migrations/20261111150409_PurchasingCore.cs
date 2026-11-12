using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Purchase.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PurchasingCore : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_Partner_Company_ID_Partner_ID",
                schema: "Purchase",
                table: "Partner",
                columns: new[] { "Company_ID", "Partner_ID" });

            migrationBuilder.CreateTable(
                name: "Purchase_Request",
                schema: "Purchase",
                columns: table => new
                {
                    Purchase_Request_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Department_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Project_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Purchase_Request_Number = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Purchase_Request_Reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Purchase_Request_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Purchase_Request_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Purchase_Request_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Purchase_Request_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Purchase_Request_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Purchase_Request_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Purchase_Request", x => x.Purchase_Request_ID);
                    table.UniqueConstraint("AK_Purchase_Request_Company_ID_Purchase_Request_ID", x => new { x.Company_ID, x.Purchase_Request_ID });
                });

            migrationBuilder.CreateTable(
                name: "Supplier",
                schema: "Purchase",
                columns: table => new
                {
                    Supplier_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Partner_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Supplier_Rating = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Supplier_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Supplier_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Supplier_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Supplier_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Supplier_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Supplier_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Supplier", x => x.Supplier_ID);
                    table.UniqueConstraint("AK_Supplier_Company_ID_Supplier_ID", x => new { x.Company_ID, x.Supplier_ID });
                    table.ForeignKey(
                        name: "FK_Supplier_Partner_Company_ID_Partner_ID",
                        columns: x => new { x.Company_ID, x.Partner_ID },
                        principalSchema: "Purchase",
                        principalTable: "Partner",
                        principalColumns: new[] { "Company_ID", "Partner_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Purchase_Request_Line",
                schema: "Purchase",
                columns: table => new
                {
                    Purchase_Request_Line_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Purchase_Request_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Item_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Purchase_Request_Line_Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Purchase_Request_Line_Quantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    Purchase_Request_Line_Estimated_Amount = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    Budget_Line_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Purchase_Request_Line_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Purchase_Request_Line_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Purchase_Request_Line_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Purchase_Request_Line_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Purchase_Request_Line_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Purchase_Request_Line", x => x.Purchase_Request_Line_ID);
                    table.ForeignKey(
                        name: "FK_Purchase_Request_Line_Purchase_Request_Company_ID_Purchase_Request_ID",
                        columns: x => new { x.Company_ID, x.Purchase_Request_ID },
                        principalSchema: "Purchase",
                        principalTable: "Purchase_Request",
                        principalColumns: new[] { "Company_ID", "Purchase_Request_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Purchase_Order",
                schema: "Purchase",
                columns: table => new
                {
                    Purchase_Order_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Supplier_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Purchase_Request_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Purchase_Order_Number = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Purchase_Order_Version_Number = table.Column<int>(type: "int", nullable: false),
                    Purchase_Order_Currency_Code = table.Column<string>(type: "char(3)", unicode: false, fixedLength: true, maxLength: 3, nullable: false),
                    Contract_Document_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Purchase_Order_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Purchase_Order_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Purchase_Order_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Purchase_Order_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Purchase_Order_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Purchase_Order_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Purchase_Order", x => x.Purchase_Order_ID);
                    table.UniqueConstraint("AK_Purchase_Order_Company_ID_Purchase_Order_ID", x => new { x.Company_ID, x.Purchase_Order_ID });
                    table.ForeignKey(
                        name: "FK_Purchase_Order_Purchase_Request_Company_ID_Purchase_Request_ID",
                        columns: x => new { x.Company_ID, x.Purchase_Request_ID },
                        principalSchema: "Purchase",
                        principalTable: "Purchase_Request",
                        principalColumns: new[] { "Company_ID", "Purchase_Request_ID" });
                    table.ForeignKey(
                        name: "FK_Purchase_Order_Supplier_Company_ID_Supplier_ID",
                        columns: x => new { x.Company_ID, x.Supplier_ID },
                        principalSchema: "Purchase",
                        principalTable: "Supplier",
                        principalColumns: new[] { "Company_ID", "Supplier_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Supplier_Quotation",
                schema: "Purchase",
                columns: table => new
                {
                    Supplier_Quotation_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Supplier_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Purchase_Request_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Supplier_Quotation_Amount = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    Supplier_Quotation_Currency_Code = table.Column<string>(type: "char(3)", unicode: false, fixedLength: true, maxLength: 3, nullable: false),
                    Supplier_Quotation_Valid_To = table.Column<DateOnly>(type: "date", nullable: true),
                    Document_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Supplier_Quotation_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Supplier_Quotation_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Supplier_Quotation_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Supplier_Quotation_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Supplier_Quotation_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Supplier_Quotation_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Supplier_Quotation", x => x.Supplier_Quotation_ID);
                    table.ForeignKey(
                        name: "FK_Supplier_Quotation_Purchase_Request_Company_ID_Purchase_Request_ID",
                        columns: x => new { x.Company_ID, x.Purchase_Request_ID },
                        principalSchema: "Purchase",
                        principalTable: "Purchase_Request",
                        principalColumns: new[] { "Company_ID", "Purchase_Request_ID" });
                    table.ForeignKey(
                        name: "FK_Supplier_Quotation_Supplier_Company_ID_Supplier_ID",
                        columns: x => new { x.Company_ID, x.Supplier_ID },
                        principalSchema: "Purchase",
                        principalTable: "Supplier",
                        principalColumns: new[] { "Company_ID", "Supplier_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Goods_Receipt",
                schema: "Purchase",
                columns: table => new
                {
                    Goods_Receipt_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Purchase_Order_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Stock_Movement_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Goods_Receipt_Received_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Goods_Receipt_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Goods_Receipt_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Goods_Receipt_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Goods_Receipt_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Goods_Receipt_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Goods_Receipt_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Goods_Receipt", x => x.Goods_Receipt_ID);
                    table.UniqueConstraint("AK_Goods_Receipt_Company_ID_Goods_Receipt_ID", x => new { x.Company_ID, x.Goods_Receipt_ID });
                    table.ForeignKey(
                        name: "FK_Goods_Receipt_Purchase_Order_Company_ID_Purchase_Order_ID",
                        columns: x => new { x.Company_ID, x.Purchase_Order_ID },
                        principalSchema: "Purchase",
                        principalTable: "Purchase_Order",
                        principalColumns: new[] { "Company_ID", "Purchase_Order_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Purchase_Order_Line",
                schema: "Purchase",
                columns: table => new
                {
                    Purchase_Order_Line_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Purchase_Order_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Item_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Purchase_Order_Line_Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Purchase_Order_Line_Quantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    Purchase_Order_Line_Unit_Price = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    Budget_Line_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Purchase_Order_Line_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Purchase_Order_Line_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Purchase_Order_Line_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Purchase_Order_Line_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Purchase_Order_Line_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Purchase_Order_Line", x => x.Purchase_Order_Line_ID);
                    table.UniqueConstraint("AK_Purchase_Order_Line_Company_ID_Purchase_Order_Line_ID", x => new { x.Company_ID, x.Purchase_Order_Line_ID });
                    table.ForeignKey(
                        name: "FK_Purchase_Order_Line_Purchase_Order_Company_ID_Purchase_Order_ID",
                        columns: x => new { x.Company_ID, x.Purchase_Order_ID },
                        principalSchema: "Purchase",
                        principalTable: "Purchase_Order",
                        principalColumns: new[] { "Company_ID", "Purchase_Order_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Supplier_Invoice",
                schema: "Purchase",
                columns: table => new
                {
                    Supplier_Invoice_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Supplier_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Purchase_Order_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Supplier_Invoice_Number = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Supplier_Invoice_Issued_Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Supplier_Invoice_Amount = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    Supplier_Invoice_Currency_Code = table.Column<string>(type: "char(3)", unicode: false, fixedLength: true, maxLength: 3, nullable: false),
                    Supplier_Invoice_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Supplier_Invoice_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Supplier_Invoice_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Supplier_Invoice_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Supplier_Invoice_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Supplier_Invoice_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Supplier_Invoice", x => x.Supplier_Invoice_ID);
                    table.ForeignKey(
                        name: "FK_Supplier_Invoice_Purchase_Order_Company_ID_Purchase_Order_ID",
                        columns: x => new { x.Company_ID, x.Purchase_Order_ID },
                        principalSchema: "Purchase",
                        principalTable: "Purchase_Order",
                        principalColumns: new[] { "Company_ID", "Purchase_Order_ID" });
                    table.ForeignKey(
                        name: "FK_Supplier_Invoice_Supplier_Company_ID_Supplier_ID",
                        columns: x => new { x.Company_ID, x.Supplier_ID },
                        principalSchema: "Purchase",
                        principalTable: "Supplier",
                        principalColumns: new[] { "Company_ID", "Supplier_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Goods_Receipt_Line",
                schema: "Purchase",
                columns: table => new
                {
                    Goods_Receipt_Line_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Goods_Receipt_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Purchase_Order_Line_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Goods_Receipt_Line_Accepted_Quantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    Goods_Receipt_Line_Rejected_Quantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    Goods_Receipt_Line_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Goods_Receipt_Line_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Goods_Receipt_Line_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Goods_Receipt_Line_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Goods_Receipt_Line_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Goods_Receipt_Line", x => x.Goods_Receipt_Line_ID);
                    table.ForeignKey(
                        name: "FK_Goods_Receipt_Line_Goods_Receipt_Company_ID_Goods_Receipt_ID",
                        columns: x => new { x.Company_ID, x.Goods_Receipt_ID },
                        principalSchema: "Purchase",
                        principalTable: "Goods_Receipt",
                        principalColumns: new[] { "Company_ID", "Goods_Receipt_ID" });
                    table.ForeignKey(
                        name: "FK_Goods_Receipt_Line_Purchase_Order_Line_Company_ID_Purchase_Order_Line_ID",
                        columns: x => new { x.Company_ID, x.Purchase_Order_Line_ID },
                        principalSchema: "Purchase",
                        principalTable: "Purchase_Order_Line",
                        principalColumns: new[] { "Company_ID", "Purchase_Order_Line_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Service_Acceptance",
                schema: "Purchase",
                columns: table => new
                {
                    Service_Acceptance_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Purchase_Order_Line_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Service_Acceptance_Accepted_Amount = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    Document_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Service_Acceptance_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Service_Acceptance_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Service_Acceptance_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Service_Acceptance_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Service_Acceptance_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Service_Acceptance_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Service_Acceptance", x => x.Service_Acceptance_ID);
                    table.ForeignKey(
                        name: "FK_Service_Acceptance_Purchase_Order_Line_Company_ID_Purchase_Order_Line_ID",
                        columns: x => new { x.Company_ID, x.Purchase_Order_Line_ID },
                        principalSchema: "Purchase",
                        principalTable: "Purchase_Order_Line",
                        principalColumns: new[] { "Company_ID", "Purchase_Order_Line_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Goods_Receipt_Company_ID_Purchase_Order_ID",
                schema: "Purchase",
                table: "Goods_Receipt",
                columns: new[] { "Company_ID", "Purchase_Order_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Goods_Receipt_Stock_Movement_ID",
                schema: "Purchase",
                table: "Goods_Receipt",
                column: "Stock_Movement_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Goods_Receipt_Line_Company_ID_Goods_Receipt_ID",
                schema: "Purchase",
                table: "Goods_Receipt_Line",
                columns: new[] { "Company_ID", "Goods_Receipt_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Goods_Receipt_Line_Company_ID_Purchase_Order_Line_ID",
                schema: "Purchase",
                table: "Goods_Receipt_Line",
                columns: new[] { "Company_ID", "Purchase_Order_Line_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Purchase_Order_Company_ID_Purchase_Order_Number_Purchase_Order_Version_Number",
                schema: "Purchase",
                table: "Purchase_Order",
                columns: new[] { "Company_ID", "Purchase_Order_Number", "Purchase_Order_Version_Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Purchase_Order_Company_ID_Purchase_Request_ID",
                schema: "Purchase",
                table: "Purchase_Order",
                columns: new[] { "Company_ID", "Purchase_Request_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Purchase_Order_Company_ID_Supplier_ID",
                schema: "Purchase",
                table: "Purchase_Order",
                columns: new[] { "Company_ID", "Supplier_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Purchase_Order_Contract_Document_ID",
                schema: "Purchase",
                table: "Purchase_Order",
                column: "Contract_Document_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Purchase_Order_Line_Budget_Line_ID",
                schema: "Purchase",
                table: "Purchase_Order_Line",
                column: "Budget_Line_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Purchase_Order_Line_Company_ID_Purchase_Order_ID_Purchase_Order_Line_Description",
                schema: "Purchase",
                table: "Purchase_Order_Line",
                columns: new[] { "Company_ID", "Purchase_Order_ID", "Purchase_Order_Line_Description" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Purchase_Order_Line_Item_ID",
                schema: "Purchase",
                table: "Purchase_Order_Line",
                column: "Item_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Purchase_Request_Company_ID_Purchase_Request_Number",
                schema: "Purchase",
                table: "Purchase_Request",
                columns: new[] { "Company_ID", "Purchase_Request_Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Purchase_Request_Department_ID",
                schema: "Purchase",
                table: "Purchase_Request",
                column: "Department_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Purchase_Request_Project_ID",
                schema: "Purchase",
                table: "Purchase_Request",
                column: "Project_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Purchase_Request_Line_Budget_Line_ID",
                schema: "Purchase",
                table: "Purchase_Request_Line",
                column: "Budget_Line_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Purchase_Request_Line_Company_ID_Purchase_Request_ID",
                schema: "Purchase",
                table: "Purchase_Request_Line",
                columns: new[] { "Company_ID", "Purchase_Request_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Purchase_Request_Line_Item_ID",
                schema: "Purchase",
                table: "Purchase_Request_Line",
                column: "Item_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Service_Acceptance_Company_ID_Purchase_Order_Line_ID",
                schema: "Purchase",
                table: "Service_Acceptance",
                columns: new[] { "Company_ID", "Purchase_Order_Line_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Service_Acceptance_Document_ID",
                schema: "Purchase",
                table: "Service_Acceptance",
                column: "Document_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Supplier_Company_ID_Partner_ID",
                schema: "Purchase",
                table: "Supplier",
                columns: new[] { "Company_ID", "Partner_ID" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Supplier_Invoice_Company_ID_Purchase_Order_ID",
                schema: "Purchase",
                table: "Supplier_Invoice",
                columns: new[] { "Company_ID", "Purchase_Order_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Supplier_Invoice_Company_ID_Supplier_ID_Supplier_Invoice_Number",
                schema: "Purchase",
                table: "Supplier_Invoice",
                columns: new[] { "Company_ID", "Supplier_ID", "Supplier_Invoice_Number" });

            migrationBuilder.CreateIndex(
                name: "IX_Supplier_Quotation_Company_ID_Purchase_Request_ID",
                schema: "Purchase",
                table: "Supplier_Quotation",
                columns: new[] { "Company_ID", "Purchase_Request_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Supplier_Quotation_Company_ID_Supplier_ID",
                schema: "Purchase",
                table: "Supplier_Quotation",
                columns: new[] { "Company_ID", "Supplier_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Supplier_Quotation_Document_ID",
                schema: "Purchase",
                table: "Supplier_Quotation",
                column: "Document_ID");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Goods_Receipt_Line",
                schema: "Purchase");

            migrationBuilder.DropTable(
                name: "Purchase_Request_Line",
                schema: "Purchase");

            migrationBuilder.DropTable(
                name: "Service_Acceptance",
                schema: "Purchase");

            migrationBuilder.DropTable(
                name: "Supplier_Invoice",
                schema: "Purchase");

            migrationBuilder.DropTable(
                name: "Supplier_Quotation",
                schema: "Purchase");

            migrationBuilder.DropTable(
                name: "Goods_Receipt",
                schema: "Purchase");

            migrationBuilder.DropTable(
                name: "Purchase_Order_Line",
                schema: "Purchase");

            migrationBuilder.DropTable(
                name: "Purchase_Order",
                schema: "Purchase");

            migrationBuilder.DropTable(
                name: "Purchase_Request",
                schema: "Purchase");

            migrationBuilder.DropTable(
                name: "Supplier",
                schema: "Purchase");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Partner_Company_ID_Partner_ID",
                schema: "Purchase",
                table: "Partner");
        }
    }
}
