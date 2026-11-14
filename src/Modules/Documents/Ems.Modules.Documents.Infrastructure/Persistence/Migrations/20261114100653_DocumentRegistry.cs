using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Documents.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DocumentRegistry : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Document_Assignment",
                schema: "Document",
                columns: table => new
                {
                    Document_Assignment_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Document_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Department_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Document_Assignment_Instruction = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    Document_Assignment_Due_Date = table.Column<DateOnly>(type: "date", nullable: true),
                    Document_Assignment_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Document_Assignment_Result = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    Document_Assignment_Completed_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Document_Assignment_Completed_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Document_Assignment_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Document_Assignment_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Document_Assignment_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Document_Assignment_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Document_Assignment_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Document_Assignment", x => x.Document_Assignment_ID);
                    table.ForeignKey(
                        name: "FK_Document_Assignment_Document_Company_ID_Document_ID",
                        columns: x => new { x.Company_ID, x.Document_ID },
                        principalSchema: "Document",
                        principalTable: "Document",
                        principalColumns: new[] { "Company_ID", "Document_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Document_Read_Requirement",
                schema: "Document",
                columns: table => new
                {
                    Document_Read_Requirement_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Document_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Document_Version_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Department_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Document_Read_Requirement_Due_Date = table.Column<DateOnly>(type: "date", nullable: true),
                    Document_Read_Requirement_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Document_Read_Requirement_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Document_Read_Requirement_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Document_Read_Requirement_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Document_Read_Requirement_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Document_Read_Requirement_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Document_Read_Requirement", x => x.Document_Read_Requirement_ID);
                    table.ForeignKey(
                        name: "FK_Document_Read_Requirement_Document_Company_ID_Document_ID",
                        columns: x => new { x.Company_ID, x.Document_ID },
                        principalSchema: "Document",
                        principalTable: "Document",
                        principalColumns: new[] { "Company_ID", "Document_ID" });
                    table.ForeignKey(
                        name: "FK_Document_Read_Requirement_Document_Version_Company_ID_Document_Version_ID",
                        columns: x => new { x.Company_ID, x.Document_Version_ID },
                        principalSchema: "Document",
                        principalTable: "Document_Version",
                        principalColumns: new[] { "Company_ID", "Document_Version_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Document_Type",
                schema: "Document",
                columns: table => new
                {
                    Document_Type_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Document_Type_Code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Document_Type_Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Document_Type_Symbol = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Document_Type_Retention_Years = table.Column<int>(type: "int", nullable: true),
                    Document_Type_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Document_Type_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Document_Type_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Document_Type_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Document_Type_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Document_Type_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Document_Type", x => x.Document_Type_ID);
                    table.UniqueConstraint("AK_Document_Type_Company_ID_Document_Type_ID", x => new { x.Company_ID, x.Document_Type_ID });
                });

            migrationBuilder.CreateTable(
                name: "Document_Detail",
                schema: "Document",
                columns: table => new
                {
                    Document_Detail_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Document_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Department_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Document_Type_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Document_Detail_Direction = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Document_Detail_Number = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Document_Detail_Book_Year = table.Column<int>(type: "int", nullable: true),
                    Document_Detail_Document_Date = table.Column<DateOnly>(type: "date", nullable: true),
                    Document_Detail_Received_Date = table.Column<DateOnly>(type: "date", nullable: true),
                    Document_Detail_Urgency = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Document_Detail_Counterparty = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true),
                    Document_Detail_Summary = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    Document_Detail_Retention_Until = table.Column<DateOnly>(type: "date", nullable: true),
                    Document_Detail_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Document_Detail_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Document_Detail_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Document_Detail_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Document_Detail_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Document_Detail", x => x.Document_Detail_ID);
                    table.ForeignKey(
                        name: "FK_Document_Detail_Document_Company_ID_Document_ID",
                        columns: x => new { x.Company_ID, x.Document_ID },
                        principalSchema: "Document",
                        principalTable: "Document",
                        principalColumns: new[] { "Company_ID", "Document_ID" });
                    table.ForeignKey(
                        name: "FK_Document_Detail_Document_Type_Company_ID_Document_Type_ID",
                        columns: x => new { x.Company_ID, x.Document_Type_ID },
                        principalSchema: "Document",
                        principalTable: "Document_Type",
                        principalColumns: new[] { "Company_ID", "Document_Type_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Document_Assignment_Company_ID_Department_ID_Document_Assignment_Status",
                schema: "Document",
                table: "Document_Assignment",
                columns: new[] { "Company_ID", "Department_ID", "Document_Assignment_Status" });

            migrationBuilder.CreateIndex(
                name: "IX_Document_Assignment_Company_ID_Document_ID",
                schema: "Document",
                table: "Document_Assignment",
                columns: new[] { "Company_ID", "Document_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Document_Assignment_Company_ID_Employee_ID_Document_Assignment_Status",
                schema: "Document",
                table: "Document_Assignment",
                columns: new[] { "Company_ID", "Employee_ID", "Document_Assignment_Status" });

            migrationBuilder.CreateIndex(
                name: "IX_Document_Assignment_Department_ID",
                schema: "Document",
                table: "Document_Assignment",
                column: "Department_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Document_Assignment_Employee_ID",
                schema: "Document",
                table: "Document_Assignment",
                column: "Employee_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Document_Detail_Company_ID_Department_ID",
                schema: "Document",
                table: "Document_Detail",
                columns: new[] { "Company_ID", "Department_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Document_Detail_Company_ID_Document_Detail_Retention_Until",
                schema: "Document",
                table: "Document_Detail",
                columns: new[] { "Company_ID", "Document_Detail_Retention_Until" });

            migrationBuilder.CreateIndex(
                name: "IX_Document_Detail_Company_ID_Document_ID",
                schema: "Document",
                table: "Document_Detail",
                columns: new[] { "Company_ID", "Document_ID" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Document_Detail_Company_ID_Document_Type_ID_Document_Detail_Direction_Document_Detail_Book_Year_Document_Detail_Number",
                schema: "Document",
                table: "Document_Detail",
                columns: new[] { "Company_ID", "Document_Type_ID", "Document_Detail_Direction", "Document_Detail_Book_Year", "Document_Detail_Number" },
                unique: true,
                filter: "[Document_Detail_Number] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Document_Detail_Department_ID",
                schema: "Document",
                table: "Document_Detail",
                column: "Department_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Document_Read_Requirement_Company_ID_Department_ID",
                schema: "Document",
                table: "Document_Read_Requirement",
                columns: new[] { "Company_ID", "Department_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Document_Read_Requirement_Company_ID_Document_ID",
                schema: "Document",
                table: "Document_Read_Requirement",
                columns: new[] { "Company_ID", "Document_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Document_Read_Requirement_Company_ID_Document_Version_ID_Document_Read_Requirement_Status",
                schema: "Document",
                table: "Document_Read_Requirement",
                columns: new[] { "Company_ID", "Document_Version_ID", "Document_Read_Requirement_Status" });

            migrationBuilder.CreateIndex(
                name: "IX_Document_Read_Requirement_Company_ID_Employee_ID",
                schema: "Document",
                table: "Document_Read_Requirement",
                columns: new[] { "Company_ID", "Employee_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Document_Read_Requirement_Department_ID",
                schema: "Document",
                table: "Document_Read_Requirement",
                column: "Department_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Document_Read_Requirement_Employee_ID",
                schema: "Document",
                table: "Document_Read_Requirement",
                column: "Employee_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Document_Type_Company_ID_Document_Type_Code",
                schema: "Document",
                table: "Document_Type",
                columns: new[] { "Company_ID", "Document_Type_Code" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Document_Assignment",
                schema: "Document");

            migrationBuilder.DropTable(
                name: "Document_Detail",
                schema: "Document");

            migrationBuilder.DropTable(
                name: "Document_Read_Requirement",
                schema: "Document");

            migrationBuilder.DropTable(
                name: "Document_Type",
                schema: "Document");
        }
    }
}
