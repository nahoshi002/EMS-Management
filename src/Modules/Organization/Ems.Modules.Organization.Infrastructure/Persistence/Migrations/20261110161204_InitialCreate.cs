using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Organization.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "Organization");

            migrationBuilder.CreateTable(
                name: "Company",
                schema: "Organization",
                columns: table => new
                {
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Company_Code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Company_Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Company_Time_Zone = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Company_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Company_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Company_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Company_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Company_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Company_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Company", x => x.Company_ID);
                });

            migrationBuilder.CreateTable(
                name: "Branch",
                schema: "Organization",
                columns: table => new
                {
                    Branch_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Branch_Code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Branch_Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Branch_Address = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Branch_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Branch_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Branch_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Branch_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Branch_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Branch_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Branch", x => x.Branch_ID);
                    table.UniqueConstraint("AK_Branch_Company_ID_Branch_ID", x => new { x.Company_ID, x.Branch_ID });
                    table.ForeignKey(
                        name: "FK_Branch_Company_Company_ID",
                        column: x => x.Company_ID,
                        principalSchema: "Organization",
                        principalTable: "Company",
                        principalColumn: "Company_ID");
                });

            migrationBuilder.CreateTable(
                name: "Department",
                schema: "Organization",
                columns: table => new
                {
                    Department_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Branch_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Parent_Department_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Department_Code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Department_Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Department_Effective_From = table.Column<DateOnly>(type: "date", nullable: false),
                    Department_Effective_To = table.Column<DateOnly>(type: "date", nullable: true),
                    Manager_Employee_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Department_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Department_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Department_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Department_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Department_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Department_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Department", x => x.Department_ID);
                    table.UniqueConstraint("AK_Department_Company_ID_Department_ID", x => new { x.Company_ID, x.Department_ID });
                    table.ForeignKey(
                        name: "FK_Department_Branch_Company_ID_Branch_ID",
                        columns: x => new { x.Company_ID, x.Branch_ID },
                        principalSchema: "Organization",
                        principalTable: "Branch",
                        principalColumns: new[] { "Company_ID", "Branch_ID" });
                    table.ForeignKey(
                        name: "FK_Department_Company_Company_ID",
                        column: x => x.Company_ID,
                        principalSchema: "Organization",
                        principalTable: "Company",
                        principalColumn: "Company_ID");
                    table.ForeignKey(
                        name: "FK_Department_Department_Company_ID_Parent_Department_ID",
                        columns: x => new { x.Company_ID, x.Parent_Department_ID },
                        principalSchema: "Organization",
                        principalTable: "Department",
                        principalColumns: new[] { "Company_ID", "Department_ID" });
                });

            migrationBuilder.CreateTable(
                name: "Position",
                schema: "Organization",
                columns: table => new
                {
                    Position_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Department_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Position_Code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Position_Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Position_Headcount = table.Column<int>(type: "int", nullable: false),
                    Position_Description = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Position_Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Position_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Position_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Position_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Position_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Position_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Position", x => x.Position_ID);
                    table.ForeignKey(
                        name: "FK_Position_Company_Company_ID",
                        column: x => x.Company_ID,
                        principalSchema: "Organization",
                        principalTable: "Company",
                        principalColumn: "Company_ID");
                    table.ForeignKey(
                        name: "FK_Position_Department_Company_ID_Department_ID",
                        columns: x => new { x.Company_ID, x.Department_ID },
                        principalSchema: "Organization",
                        principalTable: "Department",
                        principalColumns: new[] { "Company_ID", "Department_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Branch_Company_ID_Branch_Code",
                schema: "Organization",
                table: "Branch",
                columns: new[] { "Company_ID", "Branch_Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Company_Company_Code",
                schema: "Organization",
                table: "Company",
                column: "Company_Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Department_Company_ID_Branch_ID",
                schema: "Organization",
                table: "Department",
                columns: new[] { "Company_ID", "Branch_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Department_Company_ID_Department_Code",
                schema: "Organization",
                table: "Department",
                columns: new[] { "Company_ID", "Department_Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Department_Company_ID_Parent_Department_ID",
                schema: "Organization",
                table: "Department",
                columns: new[] { "Company_ID", "Parent_Department_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Position_Company_ID_Department_ID",
                schema: "Organization",
                table: "Position",
                columns: new[] { "Company_ID", "Department_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Position_Company_ID_Position_Code",
                schema: "Organization",
                table: "Position",
                columns: new[] { "Company_ID", "Position_Code" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Position",
                schema: "Organization");

            migrationBuilder.DropTable(
                name: "Department",
                schema: "Organization");

            migrationBuilder.DropTable(
                name: "Branch",
                schema: "Organization");

            migrationBuilder.DropTable(
                name: "Company",
                schema: "Organization");
        }
    }
}
