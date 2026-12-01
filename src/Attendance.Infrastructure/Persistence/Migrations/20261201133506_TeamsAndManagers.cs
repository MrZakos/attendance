using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Attendance.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261201133506_TeamsAndManagers : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "TeamId",
            table: "Employees",
            type: "uniqueidentifier",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "Teams",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Teams", x => new { x.TenantId, x.Id });
                table.CheckConstraint("CK_Teams_TenantId", "[TenantId] <> '00000000-0000-0000-0000-000000000000'");
                table.ForeignKey(
                    name: "FK_Teams_Tenants_TenantId",
                    column: x => x.TenantId,
                    principalTable: "Tenants",
                    principalColumn: "Id");
            });

        migrationBuilder.CreateTable(
            name: "TeamManagers",
            columns: table => new
            {
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TeamId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TeamManagers", x => new { x.TenantId, x.TeamId, x.EmployeeId });
                table.CheckConstraint("CK_TeamManagers_TenantId", "[TenantId] <> '00000000-0000-0000-0000-000000000000'");
                table.ForeignKey(
                    name: "FK_TeamManagers_Employees_TenantId_EmployeeId",
                    columns: x => new { x.TenantId, x.EmployeeId },
                    principalTable: "Employees",
                    principalColumns: new[] { "TenantId", "Id" });
                table.ForeignKey(
                    name: "FK_TeamManagers_Teams_TenantId_TeamId",
                    columns: x => new { x.TenantId, x.TeamId },
                    principalTable: "Teams",
                    principalColumns: new[] { "TenantId", "Id" });
            });

        migrationBuilder.CreateIndex(
            name: "IX_Employees_Team",
            table: "Employees",
            columns: new[] { "TenantId", "TeamId" });

        migrationBuilder.CreateIndex(
            name: "IX_TeamManagers_Employee",
            table: "TeamManagers",
            columns: new[] { "TenantId", "EmployeeId" });

        migrationBuilder.CreateIndex(
            name: "UX_Teams_Name",
            table: "Teams",
            columns: new[] { "TenantId", "Name" },
            unique: true);

        migrationBuilder.AddForeignKey(
            name: "FK_Employees_Teams_TenantId_TeamId",
            table: "Employees",
            columns: new[] { "TenantId", "TeamId" },
            principalTable: "Teams",
            principalColumns: new[] { "TenantId", "Id" });

        migrationBuilder.AddToTenantIsolation("Teams", "TeamManagers");
        migrationBuilder.GrantToAppRole("Teams", "SELECT, INSERT, UPDATE");
        migrationBuilder.GrantToAppRole("TeamManagers", "SELECT, INSERT, DELETE");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.RemoveFromTenantIsolation("Teams", "TeamManagers");

        migrationBuilder.DropForeignKey(
            name: "FK_Employees_Teams_TenantId_TeamId",
            table: "Employees");

        migrationBuilder.DropTable(
            name: "TeamManagers");

        migrationBuilder.DropTable(
            name: "Teams");

        migrationBuilder.DropIndex(
            name: "IX_Employees_Team",
            table: "Employees");

        migrationBuilder.DropColumn(
            name: "TeamId",
            table: "Employees");
    }
}
