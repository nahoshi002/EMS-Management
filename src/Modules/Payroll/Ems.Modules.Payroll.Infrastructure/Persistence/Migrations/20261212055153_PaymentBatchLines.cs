using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Payroll.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PaymentBatchLines : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Payment_Batch_Line",
                schema: "Payroll",
                columns: table => new
                {
                    Payment_Batch_Line_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Payment_Batch_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Payroll_Line_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Payment_Batch_Line_Amount = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    Payment_Batch_Line_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Payment_Batch_Line_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Payment_Batch_Line_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Payment_Batch_Line_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Payment_Batch_Line_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Payment_Batch_Line_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Payment_Batch_Line", x => x.Payment_Batch_Line_ID);
                    table.ForeignKey(
                        name: "FK_Payment_Batch_Line_Payment_Batch_Company_ID_Payment_Batch_ID",
                        columns: x => new { x.Company_ID, x.Payment_Batch_ID },
                        principalSchema: "Payroll",
                        principalTable: "Payment_Batch",
                        principalColumns: new[] { "Company_ID", "Payment_Batch_ID" });
                    table.ForeignKey(
                        name: "FK_Payment_Batch_Line_Payroll_Line_Company_ID_Payroll_Line_ID",
                        columns: x => new { x.Company_ID, x.Payroll_Line_ID },
                        principalSchema: "Payroll",
                        principalTable: "Payroll_Line",
                        principalColumns: new[] { "Company_ID", "Payroll_Line_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Payment_Batch_Line_Company_ID_Payment_Batch_ID_Payroll_Line_ID",
                schema: "Payroll",
                table: "Payment_Batch_Line",
                columns: new[] { "Company_ID", "Payment_Batch_ID", "Payroll_Line_ID" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Payment_Batch_Line_Company_ID_Payroll_Line_ID_Payment_Batch_Line_Status",
                schema: "Payroll",
                table: "Payment_Batch_Line",
                columns: new[] { "Company_ID", "Payroll_Line_ID", "Payment_Batch_Line_Status" });

            migrationBuilder.CreateIndex(
                name: "IX_Payment_Batch_Line_Employee_ID",
                schema: "Payroll",
                table: "Payment_Batch_Line",
                column: "Employee_ID");

            // Rà soát A1: dòng chi cho lô đã có trước bảng này. Lô đang chờ kết quả → dòng chờ (thực lĩnh dương); lô đã chi đủ → dòng đã chi.
            // Lô chi một phần cũ: người chưa nhận chỉ ghi trong Audit_Log nên không tạo dòng – phần đã chi lấy theo lệnh ngân hàng (PaymentLedger);
            // lô bổ sung cho kỳ đó cần đối chiếu tay với Audit_Log.
            migrationBuilder.Sql("""
                INSERT INTO [Payroll].[Payment_Batch_Line] ([Payment_Batch_Line_ID], [Payment_Batch_ID], [Payroll_Line_ID], [Employee_ID],
                    [Payment_Batch_Line_Amount], [Payment_Batch_Line_Status], [Payment_Batch_Line_Created_At], [Company_ID])
                SELECT NEWID(), b.[Payment_Batch_ID], l.[Payroll_Line_ID], l.[Employee_ID], l.[Payroll_Line_Net_Amount],
                    CASE b.[Payment_Batch_Status] WHEN N'Paid' THEN N'Paid' ELSE N'Pending' END, SYSDATETIMEOFFSET(), b.[Company_ID]
                FROM [Payroll].[Payment_Batch] b
                JOIN [Payroll].[Payroll_Line] l ON l.[Company_ID] = b.[Company_ID] AND l.[Payroll_Period_ID] = b.[Payroll_Period_ID]
                WHERE b.[Payment_Batch_Status] IN (N'Requested', N'Paid') AND l.[Payroll_Line_Net_Amount] > 0
                    AND NOT EXISTS (SELECT 1 FROM [Payroll].[Payment_Batch_Line] x
                                    WHERE x.[Company_ID] = b.[Company_ID] AND x.[Payment_Batch_ID] = b.[Payment_Batch_ID] AND x.[Payroll_Line_ID] = l.[Payroll_Line_ID]);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Payment_Batch_Line",
                schema: "Payroll");
        }
    }
}
