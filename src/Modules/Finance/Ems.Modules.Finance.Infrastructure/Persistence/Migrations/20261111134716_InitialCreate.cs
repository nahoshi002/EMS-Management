using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Finance.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "Finance");

            migrationBuilder.CreateTable(
                name: "Budget",
                schema: "Finance",
                columns: table => new
                {
                    Budget_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Department_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Project_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Budget_Code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Budget_Version_Number = table.Column<int>(type: "int", nullable: false),
                    Budget_Start_Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Budget_End_Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Budget_Currency_Code = table.Column<string>(type: "char(3)", unicode: false, fixedLength: true, maxLength: 3, nullable: false),
                    Budget_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Budget_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Budget_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Budget_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Budget_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Budget_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Budget", x => x.Budget_ID);
                    table.UniqueConstraint("AK_Budget_Company_ID_Budget_ID", x => new { x.Company_ID, x.Budget_ID });
                });

            migrationBuilder.CreateTable(
                name: "Debt",
                schema: "Finance",
                columns: table => new
                {
                    Debt_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Partner_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Debt_Source_Type = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Debt_Source_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Debt_Type = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Debt_Amount = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    Debt_Currency_Code = table.Column<string>(type: "char(3)", unicode: false, fixedLength: true, maxLength: 3, nullable: false),
                    Debt_Due_Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Debt_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Debt_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Debt_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Debt_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Debt_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Debt_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Debt", x => x.Debt_ID);
                    table.UniqueConstraint("AK_Debt_Company_ID_Debt_ID", x => new { x.Company_ID, x.Debt_ID });
                });

            migrationBuilder.CreateTable(
                name: "Finance_Request",
                schema: "Finance",
                columns: table => new
                {
                    Finance_Request_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Partner_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Finance_Request_Type = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Finance_Request_Amount = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    Finance_Request_Currency_Code = table.Column<string>(type: "char(3)", unicode: false, fixedLength: true, maxLength: 3, nullable: false),
                    Finance_Request_Due_Date = table.Column<DateOnly>(type: "date", nullable: true),
                    Finance_Request_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Finance_Request_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Finance_Request_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Finance_Request_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Finance_Request_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Finance_Request_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Finance_Request", x => x.Finance_Request_ID);
                    table.UniqueConstraint("AK_Finance_Request_Company_ID_Finance_Request_ID", x => new { x.Company_ID, x.Finance_Request_ID });
                });

            migrationBuilder.CreateTable(
                name: "Budget_Line",
                schema: "Finance",
                columns: table => new
                {
                    Budget_Line_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Budget_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Budget_Line_Category_Code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Budget_Line_Approved_Amount = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    Budget_Line_Adjustment_Amount = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    Budget_Line_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Budget_Line_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Budget_Line_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Budget_Line_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Budget_Line_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Budget_Line", x => x.Budget_Line_ID);
                    table.UniqueConstraint("AK_Budget_Line_Company_ID_Budget_Line_ID", x => new { x.Company_ID, x.Budget_Line_ID });
                    table.ForeignKey(
                        name: "FK_Budget_Line_Budget_Company_ID_Budget_ID",
                        columns: x => new { x.Company_ID, x.Budget_ID },
                        principalSchema: "Finance",
                        principalTable: "Budget",
                        principalColumns: new[] { "Company_ID", "Budget_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Payment",
                schema: "Finance",
                columns: table => new
                {
                    Payment_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Finance_Request_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Partner_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Payment_Reference = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Payment_Amount = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    Payment_Currency_Code = table.Column<string>(type: "char(3)", unicode: false, fixedLength: true, maxLength: 3, nullable: false),
                    Payment_Occurred_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Payment_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Payment_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Payment_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Payment_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Payment_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Payment_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Payment", x => x.Payment_ID);
                    table.UniqueConstraint("AK_Payment_Company_ID_Payment_ID", x => new { x.Company_ID, x.Payment_ID });
                    table.ForeignKey(
                        name: "FK_Payment_Finance_Request_Company_ID_Finance_Request_ID",
                        columns: x => new { x.Company_ID, x.Finance_Request_ID },
                        principalSchema: "Finance",
                        principalTable: "Finance_Request",
                        principalColumns: new[] { "Company_ID", "Finance_Request_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Budget_Reservation",
                schema: "Finance",
                columns: table => new
                {
                    Budget_Reservation_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Budget_Line_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Budget_Reservation_Source_Type = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Budget_Reservation_Source_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Budget_Reservation_Amount = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    Budget_Reservation_Released_Amount = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    Budget_Reservation_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Budget_Reservation_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Budget_Reservation_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Budget_Reservation_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Budget_Reservation_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Budget_Reservation_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Budget_Reservation", x => x.Budget_Reservation_ID);
                    table.ForeignKey(
                        name: "FK_Budget_Reservation_Budget_Line_Company_ID_Budget_Line_ID",
                        columns: x => new { x.Company_ID, x.Budget_Line_ID },
                        principalSchema: "Finance",
                        principalTable: "Budget_Line",
                        principalColumns: new[] { "Company_ID", "Budget_Line_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Debt_Settlement",
                schema: "Finance",
                columns: table => new
                {
                    Debt_Settlement_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Debt_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Payment_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Debt_Settlement_Amount = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Debt_Settlement_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Debt_Settlement_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Debt_Settlement", x => x.Debt_Settlement_ID);
                    table.ForeignKey(
                        name: "FK_Debt_Settlement_Debt_Company_ID_Debt_ID",
                        columns: x => new { x.Company_ID, x.Debt_ID },
                        principalSchema: "Finance",
                        principalTable: "Debt",
                        principalColumns: new[] { "Company_ID", "Debt_ID" });
                    table.ForeignKey(
                        name: "FK_Debt_Settlement_Payment_Company_ID_Payment_ID",
                        columns: x => new { x.Company_ID, x.Payment_ID },
                        principalSchema: "Finance",
                        principalTable: "Payment",
                        principalColumns: new[] { "Company_ID", "Payment_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Budget_Company_ID_Budget_Code_Budget_Version_Number",
                schema: "Finance",
                table: "Budget",
                columns: new[] { "Company_ID", "Budget_Code", "Budget_Version_Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Budget_Department_ID",
                schema: "Finance",
                table: "Budget",
                column: "Department_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Budget_Project_ID",
                schema: "Finance",
                table: "Budget",
                column: "Project_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Budget_Line_Company_ID_Budget_ID_Budget_Line_Category_Code",
                schema: "Finance",
                table: "Budget_Line",
                columns: new[] { "Company_ID", "Budget_ID", "Budget_Line_Category_Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Budget_Reservation_Budget_Reservation_Source_Type_Budget_Reservation_Source_ID",
                schema: "Finance",
                table: "Budget_Reservation",
                columns: new[] { "Budget_Reservation_Source_Type", "Budget_Reservation_Source_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Budget_Reservation_Company_ID_Budget_Line_ID",
                schema: "Finance",
                table: "Budget_Reservation",
                columns: new[] { "Company_ID", "Budget_Line_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Budget_Reservation_Company_ID_Budget_Reservation_Source_Type_Budget_Reservation_Source_ID",
                schema: "Finance",
                table: "Budget_Reservation",
                columns: new[] { "Company_ID", "Budget_Reservation_Source_Type", "Budget_Reservation_Source_ID" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Debt_Company_ID_Debt_Source_Type_Debt_Source_ID",
                schema: "Finance",
                table: "Debt",
                columns: new[] { "Company_ID", "Debt_Source_Type", "Debt_Source_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Debt_Debt_Source_Type_Debt_Source_ID",
                schema: "Finance",
                table: "Debt",
                columns: new[] { "Debt_Source_Type", "Debt_Source_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Debt_Partner_ID",
                schema: "Finance",
                table: "Debt",
                column: "Partner_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Debt_Settlement_Company_ID_Debt_ID",
                schema: "Finance",
                table: "Debt_Settlement",
                columns: new[] { "Company_ID", "Debt_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Debt_Settlement_Company_ID_Payment_ID",
                schema: "Finance",
                table: "Debt_Settlement",
                columns: new[] { "Company_ID", "Payment_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Finance_Request_Employee_ID",
                schema: "Finance",
                table: "Finance_Request",
                column: "Employee_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Finance_Request_Partner_ID",
                schema: "Finance",
                table: "Finance_Request",
                column: "Partner_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Payment_Company_ID_Finance_Request_ID",
                schema: "Finance",
                table: "Payment",
                columns: new[] { "Company_ID", "Finance_Request_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Payment_Company_ID_Payment_Reference",
                schema: "Finance",
                table: "Payment",
                columns: new[] { "Company_ID", "Payment_Reference" });

            migrationBuilder.CreateIndex(
                name: "IX_Payment_Partner_ID",
                schema: "Finance",
                table: "Payment",
                column: "Partner_ID");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Budget_Reservation",
                schema: "Finance");

            migrationBuilder.DropTable(
                name: "Debt_Settlement",
                schema: "Finance");

            migrationBuilder.DropTable(
                name: "Budget_Line",
                schema: "Finance");

            migrationBuilder.DropTable(
                name: "Debt",
                schema: "Finance");

            migrationBuilder.DropTable(
                name: "Payment",
                schema: "Finance");

            migrationBuilder.DropTable(
                name: "Budget",
                schema: "Finance");

            migrationBuilder.DropTable(
                name: "Finance_Request",
                schema: "Finance");
        }
    }
}
