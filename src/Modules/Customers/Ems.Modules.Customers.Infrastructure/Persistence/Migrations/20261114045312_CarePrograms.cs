using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Customers.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CarePrograms : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Customer_Segment_Rule",
                schema: "Customer",
                columns: table => new
                {
                    Customer_Segment_Rule_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Customer_Segment_Rule_Code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Customer_Segment_Rule_Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Customer_Segment_Rule_Definition = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Customer_Segment_Rule_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Customer_Segment_Rule_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Customer_Segment_Rule_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Customer_Segment_Rule_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Customer_Segment_Rule_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Customer_Segment_Rule_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Customer_Segment_Rule", x => x.Customer_Segment_Rule_ID);
                    table.UniqueConstraint("AK_Customer_Segment_Rule_Company_ID_Customer_Segment_Rule_ID", x => new { x.Company_ID, x.Customer_Segment_Rule_ID });
                });

            migrationBuilder.CreateTable(
                name: "Care_Program",
                schema: "Customer",
                columns: table => new
                {
                    Care_Program_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Care_Program_Code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Care_Program_Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Care_Program_Trigger = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Customer_Segment_Rule_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Care_Program_Channel = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Care_Program_Subject = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    Care_Program_Message_Template = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    Care_Program_Offset_Days = table.Column<int>(type: "int", nullable: false),
                    Care_Program_Interval_Days = table.Column<int>(type: "int", nullable: true),
                    Care_Program_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Care_Program_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Care_Program_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Care_Program_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Care_Program_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Care_Program_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Care_Program", x => x.Care_Program_ID);
                    table.UniqueConstraint("AK_Care_Program_Company_ID_Care_Program_ID", x => new { x.Company_ID, x.Care_Program_ID });
                    table.ForeignKey(
                        name: "FK_Care_Program_Customer_Segment_Rule_Company_ID_Customer_Segment_Rule_ID",
                        columns: x => new { x.Company_ID, x.Customer_Segment_Rule_ID },
                        principalSchema: "Customer",
                        principalTable: "Customer_Segment_Rule",
                        principalColumns: new[] { "Company_ID", "Customer_Segment_Rule_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Care_Program_Run",
                schema: "Customer",
                columns: table => new
                {
                    Care_Program_Run_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Care_Program_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Contact_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Care_Program_Run_Key = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Care_Program_Run_Due_On = table.Column<DateOnly>(type: "date", nullable: false),
                    Care_Program_Run_Outcome = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Care_Program_Run_Detail = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Care_Program_Run_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Care_Program_Run_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Care_Program_Run_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Care_Program_Run_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Care_Program_Run_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Care_Program_Run", x => x.Care_Program_Run_ID);
                    table.ForeignKey(
                        name: "FK_Care_Program_Run_Care_Program_Company_ID_Care_Program_ID",
                        columns: x => new { x.Company_ID, x.Care_Program_ID },
                        principalSchema: "Customer",
                        principalTable: "Care_Program",
                        principalColumns: new[] { "Company_ID", "Care_Program_ID" });
                    table.ForeignKey(
                        name: "FK_Care_Program_Run_Contact_Company_ID_Contact_ID",
                        columns: x => new { x.Company_ID, x.Contact_ID },
                        principalSchema: "Customer",
                        principalTable: "Contact",
                        principalColumns: new[] { "Company_ID", "Contact_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Care_Program_Company_ID_Care_Program_Code",
                schema: "Customer",
                table: "Care_Program",
                columns: new[] { "Company_ID", "Care_Program_Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Care_Program_Company_ID_Customer_Segment_Rule_ID",
                schema: "Customer",
                table: "Care_Program",
                columns: new[] { "Company_ID", "Customer_Segment_Rule_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Care_Program_Run_Company_ID_Care_Program_ID_Contact_ID_Care_Program_Run_Key",
                schema: "Customer",
                table: "Care_Program_Run",
                columns: new[] { "Company_ID", "Care_Program_ID", "Contact_ID", "Care_Program_Run_Key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Care_Program_Run_Company_ID_Care_Program_Run_Outcome_Care_Program_Run_Due_On",
                schema: "Customer",
                table: "Care_Program_Run",
                columns: new[] { "Company_ID", "Care_Program_Run_Outcome", "Care_Program_Run_Due_On" });

            migrationBuilder.CreateIndex(
                name: "IX_Care_Program_Run_Company_ID_Contact_ID",
                schema: "Customer",
                table: "Care_Program_Run",
                columns: new[] { "Company_ID", "Contact_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Customer_Segment_Rule_Company_ID_Customer_Segment_Rule_Code",
                schema: "Customer",
                table: "Customer_Segment_Rule",
                columns: new[] { "Company_ID", "Customer_Segment_Rule_Code" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Care_Program_Run",
                schema: "Customer");

            migrationBuilder.DropTable(
                name: "Care_Program",
                schema: "Customer");

            migrationBuilder.DropTable(
                name: "Customer_Segment_Rule",
                schema: "Customer");
        }
    }
}
