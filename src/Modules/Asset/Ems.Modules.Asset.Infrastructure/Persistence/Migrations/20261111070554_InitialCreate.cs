using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Asset.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "Asset");

            migrationBuilder.CreateTable(
                name: "Equipment_Type",
                schema: "Asset",
                columns: table => new
                {
                    Equipment_Type_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Equipment_Type_Code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Equipment_Type_Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Equipment_Type_Policy_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Equipment_Type_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Equipment_Type_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Equipment_Type_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Equipment_Type_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Equipment_Type_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Equipment_Type", x => x.Equipment_Type_ID);
                    table.UniqueConstraint("AK_Equipment_Type_Company_ID_Equipment_Type_ID", x => new { x.Company_ID, x.Equipment_Type_ID });
                });

            migrationBuilder.CreateTable(
                name: "Equipment",
                schema: "Asset",
                columns: table => new
                {
                    Equipment_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Equipment_Type_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Item_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Equipment_Code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Equipment_Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Equipment_Model = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Equipment_Serial_Number = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    Equipment_Technical_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Equipment_Lifecycle_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Equipment_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Equipment_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Equipment_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Equipment_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Equipment_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Equipment", x => x.Equipment_ID);
                    table.UniqueConstraint("AK_Equipment_Company_ID_Equipment_ID", x => new { x.Company_ID, x.Equipment_ID });
                    table.ForeignKey(
                        name: "FK_Equipment_Equipment_Type_Company_ID_Equipment_Type_ID",
                        columns: x => new { x.Company_ID, x.Equipment_Type_ID },
                        principalSchema: "Asset",
                        principalTable: "Equipment_Type",
                        principalColumns: new[] { "Company_ID", "Equipment_Type_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Equipment_Assignment",
                schema: "Asset",
                columns: table => new
                {
                    Equipment_Assignment_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Equipment_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Employee_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Department_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Equipment_Assignment_Start_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Equipment_Assignment_End_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Equipment_Assignment_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Equipment_Assignment_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Equipment_Assignment_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Equipment_Assignment_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Equipment_Assignment_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Equipment_Assignment_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Equipment_Assignment", x => x.Equipment_Assignment_ID);
                    table.ForeignKey(
                        name: "FK_Equipment_Assignment_Equipment_Company_ID_Equipment_ID",
                        columns: x => new { x.Company_ID, x.Equipment_ID },
                        principalSchema: "Asset",
                        principalTable: "Equipment",
                        principalColumns: new[] { "Company_ID", "Equipment_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Equipment_Booking",
                schema: "Asset",
                columns: table => new
                {
                    Equipment_Booking_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Equipment_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Requested_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Equipment_Booking_Start_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Equipment_Booking_End_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Equipment_Booking_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Equipment_Booking_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Equipment_Booking_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Equipment_Booking_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Equipment_Booking_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Equipment_Booking_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Equipment_Booking", x => x.Equipment_Booking_ID);
                    table.UniqueConstraint("AK_Equipment_Booking_Company_ID_Equipment_Booking_ID", x => new { x.Company_ID, x.Equipment_Booking_ID });
                    table.ForeignKey(
                        name: "FK_Equipment_Booking_Equipment_Company_ID_Equipment_ID",
                        columns: x => new { x.Company_ID, x.Equipment_ID },
                        principalSchema: "Asset",
                        principalTable: "Equipment",
                        principalColumns: new[] { "Company_ID", "Equipment_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Equipment_Certificate",
                schema: "Asset",
                columns: table => new
                {
                    Equipment_Certificate_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Equipment_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Previous_Certificate_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Equipment_Certificate_Kind = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Equipment_Certificate_Number = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Equipment_Certificate_Issuer = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Equipment_Certificate_Performed_Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Equipment_Certificate_Issued_Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Equipment_Certificate_Valid_From = table.Column<DateOnly>(type: "date", nullable: false),
                    Equipment_Certificate_Valid_To = table.Column<DateOnly>(type: "date", nullable: true),
                    Equipment_Certificate_Valid_From_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Equipment_Certificate_Valid_Until_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Equipment_Certificate_Time_Basis = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Equipment_Certificate_No_Expiry = table.Column<bool>(type: "bit", nullable: false),
                    Equipment_Certificate_Acceptance_Result = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Equipment_Certificate_Verification_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Equipment_Certificate_Lifecycle_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Reviewer_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Equipment_Certificate_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Equipment_Certificate_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Equipment_Certificate_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Equipment_Certificate_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Equipment_Certificate_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Equipment_Certificate", x => x.Equipment_Certificate_ID);
                    table.UniqueConstraint("AK_Equipment_Certificate_Company_ID_Equipment_Certificate_ID", x => new { x.Company_ID, x.Equipment_Certificate_ID });
                    table.ForeignKey(
                        name: "FK_Equipment_Certificate_Equipment_Certificate_Company_ID_Previous_Certificate_ID",
                        columns: x => new { x.Company_ID, x.Previous_Certificate_ID },
                        principalSchema: "Asset",
                        principalTable: "Equipment_Certificate",
                        principalColumns: new[] { "Company_ID", "Equipment_Certificate_ID" });
                    table.ForeignKey(
                        name: "FK_Equipment_Certificate_Equipment_Company_ID_Equipment_ID",
                        columns: x => new { x.Company_ID, x.Equipment_ID },
                        principalSchema: "Asset",
                        principalTable: "Equipment",
                        principalColumns: new[] { "Company_ID", "Equipment_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Equipment_Requirement",
                schema: "Asset",
                columns: table => new
                {
                    Equipment_Requirement_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Equipment_Type_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Equipment_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Equipment_Requirement_Kind = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Equipment_Requirement_Scope = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Equipment_Requirement_Is_Required = table.Column<bool>(type: "bit", nullable: false),
                    Equipment_Requirement_Expiry_Required = table.Column<bool>(type: "bit", nullable: false),
                    Equipment_Requirement_Version_Number = table.Column<int>(type: "int", nullable: false),
                    Equipment_Requirement_Effective_From = table.Column<DateOnly>(type: "date", nullable: false),
                    Equipment_Requirement_Effective_To = table.Column<DateOnly>(type: "date", nullable: true),
                    Equipment_Requirement_Basis = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Equipment_Requirement_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Equipment_Requirement_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Equipment_Requirement_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Equipment_Requirement_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Equipment_Requirement_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Equipment_Requirement", x => x.Equipment_Requirement_ID);
                    table.ForeignKey(
                        name: "FK_Equipment_Requirement_Equipment_Company_ID_Equipment_ID",
                        columns: x => new { x.Company_ID, x.Equipment_ID },
                        principalSchema: "Asset",
                        principalTable: "Equipment",
                        principalColumns: new[] { "Company_ID", "Equipment_ID" });
                    table.ForeignKey(
                        name: "FK_Equipment_Requirement_Equipment_Type_Company_ID_Equipment_Type_ID",
                        columns: x => new { x.Company_ID, x.Equipment_Type_ID },
                        principalSchema: "Asset",
                        principalTable: "Equipment_Type",
                        principalColumns: new[] { "Company_ID", "Equipment_Type_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Maintenance_Request",
                schema: "Asset",
                columns: table => new
                {
                    Maintenance_Request_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Equipment_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Maintenance_Request_Type = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Maintenance_Request_Due_Date = table.Column<DateOnly>(type: "date", nullable: true),
                    Maintenance_Request_Cost = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: true),
                    Maintenance_Request_Result = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Maintenance_Request_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Maintenance_Request_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Maintenance_Request_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Maintenance_Request_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Maintenance_Request_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Maintenance_Request_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Maintenance_Request", x => x.Maintenance_Request_ID);
                    table.ForeignKey(
                        name: "FK_Maintenance_Request_Equipment_Company_ID_Equipment_ID",
                        columns: x => new { x.Company_ID, x.Equipment_ID },
                        principalSchema: "Asset",
                        principalTable: "Equipment",
                        principalColumns: new[] { "Company_ID", "Equipment_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Equipment_Eligibility_Log",
                schema: "Asset",
                columns: table => new
                {
                    Equipment_Eligibility_Log_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Equipment_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Equipment_Booking_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Equipment_Eligibility_Log_Evaluated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Equipment_Eligibility_Log_Use_From = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Equipment_Eligibility_Log_Use_To = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Equipment_Eligibility_Log_Result = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Equipment_Eligibility_Log_Reasons = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Equipment_Eligibility_Log_Evidence_Snapshot = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Equipment_Eligibility_Log_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Equipment_Eligibility_Log_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Equipment_Eligibility_Log", x => x.Equipment_Eligibility_Log_ID);
                    table.ForeignKey(
                        name: "FK_Equipment_Eligibility_Log_Equipment_Booking_Company_ID_Equipment_Booking_ID",
                        columns: x => new { x.Company_ID, x.Equipment_Booking_ID },
                        principalSchema: "Asset",
                        principalTable: "Equipment_Booking",
                        principalColumns: new[] { "Company_ID", "Equipment_Booking_ID" });
                    table.ForeignKey(
                        name: "FK_Equipment_Eligibility_Log_Equipment_Company_ID_Equipment_ID",
                        columns: x => new { x.Company_ID, x.Equipment_ID },
                        principalSchema: "Asset",
                        principalTable: "Equipment",
                        principalColumns: new[] { "Company_ID", "Equipment_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Equipment_Certificate_Document",
                schema: "Asset",
                columns: table => new
                {
                    Equipment_Certificate_Document_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Equipment_Certificate_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Document_Version_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Equipment_Certificate_Document_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Equipment_Certificate_Document_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Equipment_Certificate_Document", x => x.Equipment_Certificate_Document_ID);
                    table.ForeignKey(
                        name: "FK_Equipment_Certificate_Document_Equipment_Certificate_Company_ID_Equipment_Certificate_ID",
                        columns: x => new { x.Company_ID, x.Equipment_Certificate_ID },
                        principalSchema: "Asset",
                        principalTable: "Equipment_Certificate",
                        principalColumns: new[] { "Company_ID", "Equipment_Certificate_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Equipment_Certificate_Scope",
                schema: "Asset",
                columns: table => new
                {
                    Equipment_Certificate_Scope_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Equipment_Certificate_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Equipment_Certificate_Scope_Parameter = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Equipment_Certificate_Scope_Range = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    Equipment_Certificate_Scope_Unit = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Equipment_Certificate_Scope_Assessment = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Equipment_Certificate_Scope_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Equipment_Certificate_Scope_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Equipment_Certificate_Scope_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Equipment_Certificate_Scope_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Equipment_Certificate_Scope_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Equipment_Certificate_Scope", x => x.Equipment_Certificate_Scope_ID);
                    table.ForeignKey(
                        name: "FK_Equipment_Certificate_Scope_Equipment_Certificate_Company_ID_Equipment_Certificate_ID",
                        columns: x => new { x.Company_ID, x.Equipment_Certificate_ID },
                        principalSchema: "Asset",
                        principalTable: "Equipment_Certificate",
                        principalColumns: new[] { "Company_ID", "Equipment_Certificate_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Equipment_Company_ID_Equipment_Code",
                schema: "Asset",
                table: "Equipment",
                columns: new[] { "Company_ID", "Equipment_Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Equipment_Company_ID_Equipment_Type_ID",
                schema: "Asset",
                table: "Equipment",
                columns: new[] { "Company_ID", "Equipment_Type_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Equipment_Item_ID",
                schema: "Asset",
                table: "Equipment",
                column: "Item_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Equipment_Assignment_Company_ID_Equipment_ID_Equipment_Assignment_Start_At",
                schema: "Asset",
                table: "Equipment_Assignment",
                columns: new[] { "Company_ID", "Equipment_ID", "Equipment_Assignment_Start_At" });

            migrationBuilder.CreateIndex(
                name: "IX_Equipment_Assignment_Department_ID",
                schema: "Asset",
                table: "Equipment_Assignment",
                column: "Department_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Equipment_Assignment_Employee_ID",
                schema: "Asset",
                table: "Equipment_Assignment",
                column: "Employee_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Equipment_Booking_Company_ID_Equipment_ID_Equipment_Booking_Start_At",
                schema: "Asset",
                table: "Equipment_Booking",
                columns: new[] { "Company_ID", "Equipment_ID", "Equipment_Booking_Start_At" });

            migrationBuilder.CreateIndex(
                name: "IX_Equipment_Booking_Requested_By_User_ID",
                schema: "Asset",
                table: "Equipment_Booking",
                column: "Requested_By_User_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Equipment_Certificate_Company_ID_Equipment_ID_Equipment_Certificate_Kind_Equipment_Certificate_Valid_From_At",
                schema: "Asset",
                table: "Equipment_Certificate",
                columns: new[] { "Company_ID", "Equipment_ID", "Equipment_Certificate_Kind", "Equipment_Certificate_Valid_From_At" });

            migrationBuilder.CreateIndex(
                name: "IX_Equipment_Certificate_Company_ID_Previous_Certificate_ID",
                schema: "Asset",
                table: "Equipment_Certificate",
                columns: new[] { "Company_ID", "Previous_Certificate_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Equipment_Certificate_Reviewer_User_ID",
                schema: "Asset",
                table: "Equipment_Certificate",
                column: "Reviewer_User_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Equipment_Certificate_Document_Company_ID_Equipment_Certificate_ID_Document_Version_ID",
                schema: "Asset",
                table: "Equipment_Certificate_Document",
                columns: new[] { "Company_ID", "Equipment_Certificate_ID", "Document_Version_ID" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Equipment_Certificate_Document_Document_Version_ID",
                schema: "Asset",
                table: "Equipment_Certificate_Document",
                column: "Document_Version_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Equipment_Certificate_Scope_Company_ID_Equipment_Certificate_ID",
                schema: "Asset",
                table: "Equipment_Certificate_Scope",
                columns: new[] { "Company_ID", "Equipment_Certificate_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Equipment_Eligibility_Log_Company_ID_Equipment_Booking_ID",
                schema: "Asset",
                table: "Equipment_Eligibility_Log",
                columns: new[] { "Company_ID", "Equipment_Booking_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Equipment_Eligibility_Log_Company_ID_Equipment_ID",
                schema: "Asset",
                table: "Equipment_Eligibility_Log",
                columns: new[] { "Company_ID", "Equipment_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Equipment_Requirement_Company_ID_Equipment_ID",
                schema: "Asset",
                table: "Equipment_Requirement",
                columns: new[] { "Company_ID", "Equipment_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Equipment_Requirement_Company_ID_Equipment_Type_ID_Equipment_ID_Equipment_Requirement_Kind_Equipment_Requirement_Version_Num~",
                schema: "Asset",
                table: "Equipment_Requirement",
                columns: new[] { "Company_ID", "Equipment_Type_ID", "Equipment_ID", "Equipment_Requirement_Kind", "Equipment_Requirement_Version_Number" },
                unique: true,
                filter: "[Equipment_Type_ID] IS NOT NULL AND [Equipment_ID] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Equipment_Type_Company_ID_Equipment_Type_Code",
                schema: "Asset",
                table: "Equipment_Type",
                columns: new[] { "Company_ID", "Equipment_Type_Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Maintenance_Request_Company_ID_Equipment_ID",
                schema: "Asset",
                table: "Maintenance_Request",
                columns: new[] { "Company_ID", "Equipment_ID" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Equipment_Assignment",
                schema: "Asset");

            migrationBuilder.DropTable(
                name: "Equipment_Certificate_Document",
                schema: "Asset");

            migrationBuilder.DropTable(
                name: "Equipment_Certificate_Scope",
                schema: "Asset");

            migrationBuilder.DropTable(
                name: "Equipment_Eligibility_Log",
                schema: "Asset");

            migrationBuilder.DropTable(
                name: "Equipment_Requirement",
                schema: "Asset");

            migrationBuilder.DropTable(
                name: "Maintenance_Request",
                schema: "Asset");

            migrationBuilder.DropTable(
                name: "Equipment_Certificate",
                schema: "Asset");

            migrationBuilder.DropTable(
                name: "Equipment_Booking",
                schema: "Asset");

            migrationBuilder.DropTable(
                name: "Equipment",
                schema: "Asset");

            migrationBuilder.DropTable(
                name: "Equipment_Type",
                schema: "Asset");
        }
    }
}
