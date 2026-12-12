using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Asset.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EquipmentOriginRecertification : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Equipment_Origin",
                schema: "Asset",
                columns: table => new
                {
                    Equipment_Origin_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Equipment_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Equipment_Origin_Source_Type = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Equipment_Origin_Source_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Equipment_Origin_Sequence = table.Column<int>(type: "int", nullable: false),
                    Equipment_Origin_Reference_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Equipment_Origin_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Equipment_Origin_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Equipment_Origin_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Equipment_Origin_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Equipment_Origin_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Equipment_Origin", x => x.Equipment_Origin_ID);
                    table.ForeignKey(
                        name: "FK_Equipment_Origin_Equipment_Company_ID_Equipment_ID",
                        columns: x => new { x.Company_ID, x.Equipment_ID },
                        principalSchema: "Asset",
                        principalTable: "Equipment",
                        principalColumns: new[] { "Company_ID", "Equipment_ID" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Equipment_Origin_Company_ID_Equipment_ID",
                schema: "Asset",
                table: "Equipment_Origin",
                columns: new[] { "Company_ID", "Equipment_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Equipment_Origin_Company_ID_Equipment_Origin_Source_Type_Equipment_Origin_Source_ID_Equipment_Origin_Sequence",
                schema: "Asset",
                table: "Equipment_Origin",
                columns: new[] { "Company_ID", "Equipment_Origin_Source_Type", "Equipment_Origin_Source_ID", "Equipment_Origin_Sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Equipment_Origin_Equipment_Origin_Source_Type_Equipment_Origin_Source_ID",
                schema: "Asset",
                table: "Equipment_Origin",
                columns: new[] { "Equipment_Origin_Source_Type", "Equipment_Origin_Source_ID" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Equipment_Origin",
                schema: "Asset");
        }
    }
}
