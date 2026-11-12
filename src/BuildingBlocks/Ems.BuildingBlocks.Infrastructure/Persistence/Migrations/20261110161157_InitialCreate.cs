using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.BuildingBlocks.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "Platform");

            migrationBuilder.EnsureSchema(
                name: "Communication");

            migrationBuilder.CreateTable(
                name: "Audit_Log",
                schema: "Platform",
                columns: table => new
                {
                    Audit_Log_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Actor_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Audit_Log_Resource_Type = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Audit_Log_Resource_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Audit_Log_Action = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Audit_Log_Before_After = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Audit_Log_Correlation_ID = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Audit_Log_Occurred_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Audit_Log_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Audit_Log_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Audit_Log", x => x.Audit_Log_ID);
                });

            migrationBuilder.CreateTable(
                name: "Outbox_Event",
                schema: "Communication",
                columns: table => new
                {
                    Outbox_Event_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Company_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Outbox_Event_Source_Type = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Outbox_Event_Source_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Outbox_Event_Deduplication_Key = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Outbox_Event_Payload = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Outbox_Event_State = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Outbox_Event_Next_Attempt_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Outbox_Event_Lease_Until = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Outbox_Event_Created_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Outbox_Event_Created_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Outbox_Event_Updated_At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Outbox_Event_Updated_By_User_ID = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Outbox_Event_Row_Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Outbox_Event", x => x.Outbox_Event_ID);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Audit_Log_Audit_Log_Correlation_ID",
                schema: "Platform",
                table: "Audit_Log",
                column: "Audit_Log_Correlation_ID");

            migrationBuilder.CreateIndex(
                name: "IX_Audit_Log_Company_ID_Audit_Log_Resource_Type_Audit_Log_Resource_ID",
                schema: "Platform",
                table: "Audit_Log",
                columns: new[] { "Company_ID", "Audit_Log_Resource_Type", "Audit_Log_Resource_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Outbox_Event_Company_ID_Outbox_Event_Deduplication_Key",
                schema: "Communication",
                table: "Outbox_Event",
                columns: new[] { "Company_ID", "Outbox_Event_Deduplication_Key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Outbox_Event_Outbox_Event_Source_Type_Outbox_Event_Source_ID",
                schema: "Communication",
                table: "Outbox_Event",
                columns: new[] { "Outbox_Event_Source_Type", "Outbox_Event_Source_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Outbox_Event_Outbox_Event_State_Outbox_Event_Next_Attempt_At",
                schema: "Communication",
                table: "Outbox_Event",
                columns: new[] { "Outbox_Event_State", "Outbox_Event_Next_Attempt_At" })
                .Annotation("SqlServer:Include", new[] { "Outbox_Event_Lease_Until" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Audit_Log",
                schema: "Platform");

            migrationBuilder.DropTable(
                name: "Outbox_Event",
                schema: "Communication");
        }
    }
}
