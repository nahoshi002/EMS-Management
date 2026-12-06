using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Payroll.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BankPayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_Payment_Batch_Company_ID_Payment_Batch_ID",
                schema: "Payroll",
                table: "Payment_Batch",
                columns: new[] { "Company_ID", "Payment_Batch_ID" });

            migrationBuilder.CreateTable(
                name: "Bank_File_Template",
                schema: "Payroll",
                columns: table => new
                {
                    Bank_File_Template_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Bank_File_Template_Bank_Code = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Bank_File_Template_Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Bank_File_Template_Format = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    Bank_File_Template_Columns = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    Bank_File_Template_Content_Template = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Bank_File_Template_Max_Rows = table.Column<int>(type: "int", nullable: true),
                    Bank_File_Template_Is_Active = table.Column<bool>(type: "bit", nullable: false),
                    Bank_File_Template_Note = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Bank_File_Template_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Bank_File_Template_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Bank_File_Template_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Bank_File_Template_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Bank_File_Template_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Bank_File_Template", x => x.Bank_File_Template_ID);
                    table.UniqueConstraint("AK_Bank_File_Template_Company_ID_Bank_File_Template_ID", x => new { x.Company_ID, x.Bank_File_Template_ID });
                });

            migrationBuilder.CreateTable(
                name: "Bank_Transfer_Order",
                schema: "Payroll",
                columns: table => new
                {
                    Bank_Transfer_Order_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Payment_Batch_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Bank_Transfer_Order_Bank_Code = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Bank_Transfer_Order_Connector = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Bank_Transfer_Order_Provider = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Bank_Transfer_Order_Client_Reference = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Bank_Transfer_Order_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Bank_Transfer_Order_Line_Count = table.Column<int>(type: "int", nullable: false),
                    Bank_Transfer_Order_Total_Amount = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    Bank_Transfer_Order_Bank_Reference = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Bank_Transfer_Order_Message = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Bank_Transfer_Order_Sent_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Bank_Transfer_Order_Checked_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Bank_Transfer_Order_Completed_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Bank_Transfer_Order_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Bank_Transfer_Order_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Bank_Transfer_Order_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Bank_Transfer_Order_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Bank_Transfer_Order_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Bank_Transfer_Order", x => x.Bank_Transfer_Order_ID);
                    table.UniqueConstraint("AK_Bank_Transfer_Order_Company_ID_Bank_Transfer_Order_ID", x => new { x.Company_ID, x.Bank_Transfer_Order_ID });
                    table.ForeignKey(
                        name: "FK_Bank_Transfer_Order_Payment_Batch_Company_ID_Payment_Batch_ID",
                        columns: x => new { x.Company_ID, x.Payment_Batch_ID },
                        principalSchema: "Payroll",
                        principalTable: "Payment_Batch",
                        principalColumns: new[] { "Company_ID", "Payment_Batch_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Payment_Batch_File",
                schema: "Payroll",
                columns: table => new
                {
                    Payment_Batch_File_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Payment_Batch_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Bank_File_Template_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Payment_Batch_File_Part = table.Column<int>(type: "int", nullable: false),
                    Payment_Batch_File_Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Payment_Batch_File_Storage_Key = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                    Payment_Batch_File_Sha256 = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Payment_Batch_File_Row_Count = table.Column<int>(type: "int", nullable: false),
                    Payment_Batch_File_Total_Amount = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    Payment_Batch_File_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Payment_Batch_File_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Payment_Batch_File_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Payment_Batch_File_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Payment_Batch_File_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Payment_Batch_File", x => x.Payment_Batch_File_ID);
                    table.ForeignKey(
                        name: "FK_Payment_Batch_File_Bank_File_Template_Company_ID_Bank_File_Template_ID",
                        columns: x => new { x.Company_ID, x.Bank_File_Template_ID },
                        principalSchema: "Payroll",
                        principalTable: "Bank_File_Template",
                        principalColumns: new[] { "Company_ID", "Bank_File_Template_ID" });
                    table.ForeignKey(
                        name: "FK_Payment_Batch_File_Payment_Batch_Company_ID_Payment_Batch_ID",
                        columns: x => new { x.Company_ID, x.Payment_Batch_ID },
                        principalSchema: "Payroll",
                        principalTable: "Payment_Batch",
                        principalColumns: new[] { "Company_ID", "Payment_Batch_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Bank_Transfer_Line",
                schema: "Payroll",
                columns: table => new
                {
                    Bank_Transfer_Line_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Bank_Transfer_Order_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Bank_Transfer_Line_Account_Number = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Bank_Transfer_Line_Holder_Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Bank_Transfer_Line_Amount = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    Bank_Transfer_Line_Content = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Bank_Transfer_Line_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Bank_Transfer_Line_Bank_Reference = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Bank_Transfer_Line_Failure_Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Bank_Transfer_Line_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Bank_Transfer_Line_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Bank_Transfer_Line_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Bank_Transfer_Line_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Bank_Transfer_Line_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Bank_Transfer_Line", x => x.Bank_Transfer_Line_ID);
                    table.ForeignKey(
                        name: "FK_Bank_Transfer_Line_Bank_Transfer_Order_Company_ID_Bank_Transfer_Order_ID",
                        columns: x => new { x.Company_ID, x.Bank_Transfer_Order_ID },
                        principalSchema: "Payroll",
                        principalTable: "Bank_Transfer_Order",
                        principalColumns: new[] { "Company_ID", "Bank_Transfer_Order_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Bank_Transfer_Line_Bank_Transfer_Order_ID_Bank_Transfer_Line_Status",
                schema: "Payroll",
                table: "Bank_Transfer_Line",
                columns: new[] { "Bank_Transfer_Order_ID", "Bank_Transfer_Line_Status" });

            migrationBuilder.CreateIndex(
                name: "IX_Bank_Transfer_Line_Company_ID_Bank_Transfer_Order_ID",
                schema: "Payroll",
                table: "Bank_Transfer_Line",
                columns: new[] { "Company_ID", "Bank_Transfer_Order_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Bank_Transfer_Line_Employee_ID",
                schema: "Payroll",
                table: "Bank_Transfer_Line",
                column: "Employee_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Bank_Transfer_Order_Bank_Transfer_Order_Client_Reference",
                schema: "Payroll",
                table: "Bank_Transfer_Order",
                column: "Bank_Transfer_Order_Client_Reference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Bank_Transfer_Order_Bank_Transfer_Order_Status_Company_ID",
                schema: "Payroll",
                table: "Bank_Transfer_Order",
                columns: new[] { "Bank_Transfer_Order_Status", "Company_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Bank_Transfer_Order_Company_ID_Payment_Batch_ID_Bank_Transfer_Order_Bank_Code_Bank_Transfer_Order_Status",
                schema: "Payroll",
                table: "Bank_Transfer_Order",
                columns: new[] { "Company_ID", "Payment_Batch_ID", "Bank_Transfer_Order_Bank_Code", "Bank_Transfer_Order_Status" });

            migrationBuilder.CreateIndex(
                name: "IX_Payment_Batch_File_Company_ID_Bank_File_Template_ID",
                schema: "Payroll",
                table: "Payment_Batch_File",
                columns: new[] { "Company_ID", "Bank_File_Template_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Payment_Batch_File_Company_ID_Payment_Batch_ID",
                schema: "Payroll",
                table: "Payment_Batch_File",
                columns: new[] { "Company_ID", "Payment_Batch_ID" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Bank_Transfer_Line",
                schema: "Payroll");

            migrationBuilder.DropTable(
                name: "Payment_Batch_File",
                schema: "Payroll");

            migrationBuilder.DropTable(
                name: "Bank_Transfer_Order",
                schema: "Payroll");

            migrationBuilder.DropTable(
                name: "Bank_File_Template",
                schema: "Payroll");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Payment_Batch_Company_ID_Payment_Batch_ID",
                schema: "Payroll",
                table: "Payment_Batch");
        }
    }
}
