using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ems.Modules.Platform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PerformanceIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Workflow_Instance_Company_ID_Workflow_Instance_Created_At",
                schema: "Platform",
                table: "Workflow_Instance",
                columns: new[] { "Company_ID", "Workflow_Instance_Created_At" });

            migrationBuilder.CreateIndex(
                name: "IX_Workflow_Instance_Company_ID_Workflow_Instance_Created_By_User_ID",
                schema: "Platform",
                table: "Workflow_Instance",
                columns: new[] { "Company_ID", "Workflow_Instance_Created_By_User_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_Signing_Request_Signing_Request_Status_Signing_Request_Expires_At_Signing_Request_Created_At",
                schema: "Platform",
                table: "Signing_Request",
                columns: new[] { "Signing_Request_Status", "Signing_Request_Expires_At", "Signing_Request_Created_At" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Workflow_Instance_Company_ID_Workflow_Instance_Created_At",
                schema: "Platform",
                table: "Workflow_Instance");

            migrationBuilder.DropIndex(
                name: "IX_Workflow_Instance_Company_ID_Workflow_Instance_Created_By_User_ID",
                schema: "Platform",
                table: "Workflow_Instance");

            migrationBuilder.DropIndex(
                name: "IX_Signing_Request_Signing_Request_Status_Signing_Request_Expires_At_Signing_Request_Created_At",
                schema: "Platform",
                table: "Signing_Request");
        }
    }
}
