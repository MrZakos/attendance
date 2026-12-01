using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Attendance.Infrastructure.Accounts.Migrations;

/// <inheritdoc />
public partial class _20261201100035_EmployeesBelongToAccounts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_AspNetUsers_TenantId",
            table: "AspNetUsers");

        migrationBuilder.CreateIndex(
            name: "UX_AspNetUsers_TenantId_Id",
            table: "AspNetUsers",
            columns: new[] { "TenantId", "Id" },
            unique: true);

        migrationBuilder.LinkEmployeesToAccounts();
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.UnlinkEmployeesFromAccounts();

        migrationBuilder.DropIndex(
            name: "UX_AspNetUsers_TenantId_Id",
            table: "AspNetUsers");

        migrationBuilder.CreateIndex(
            name: "IX_AspNetUsers_TenantId",
            table: "AspNetUsers",
            column: "TenantId");
    }
}
