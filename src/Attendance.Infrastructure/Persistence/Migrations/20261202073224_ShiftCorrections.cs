using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Attendance.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261202073224_ShiftCorrections : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "IsCorrected",
            table: "Shifts",
            type: "bit",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "IsManual",
            table: "Shifts",
            type: "bit",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<int>(
            name: "Revision",
            table: "Shifts",
            type: "int",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.CreateTable(
            name: "ShiftCorrections",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ShiftId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Kind = table.Column<byte>(type: "tinyint", nullable: false),
                Before = table.Column<string>(type: "nvarchar(max)", nullable: true),
                After = table.Column<string>(type: "nvarchar(max)", nullable: false),
                Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                ActorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", precision: 7, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ShiftCorrections", x => new { x.TenantId, x.Id });
                table.CheckConstraint("CK_ShiftCorrections_After", "ISJSON([After]) = 1");
                table.CheckConstraint("CK_ShiftCorrections_Before", "[Before] IS NULL OR ISJSON([Before]) = 1");
                table.CheckConstraint("CK_ShiftCorrections_Kind", "[Kind] BETWEEN 0 AND 2");
                table.CheckConstraint("CK_ShiftCorrections_Reason", "LEN([Reason]) > 0");
                table.CheckConstraint("CK_ShiftCorrections_TenantId", "[TenantId] <> '00000000-0000-0000-0000-000000000000'");
                table.ForeignKey(
                    name: "FK_ShiftCorrections_Shifts_TenantId_ShiftId",
                    columns: x => new { x.TenantId, x.ShiftId },
                    principalTable: "Shifts",
                    principalColumns: new[] { "TenantId", "Id" });
            });

        migrationBuilder.CreateIndex(
            name: "IX_ShiftCorrections_ShiftCreatedAt",
            table: "ShiftCorrections",
            columns: new[] { "TenantId", "ShiftId", "CreatedAtUtc" });

        migrationBuilder.AddToTenantIsolation("ShiftCorrections");
        migrationBuilder.GrantToAppRole("ShiftCorrections", "SELECT, INSERT");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.RemoveFromTenantIsolation("ShiftCorrections");

        migrationBuilder.DropTable(
            name: "ShiftCorrections");

        migrationBuilder.DropColumn(
            name: "IsCorrected",
            table: "Shifts");

        migrationBuilder.DropColumn(
            name: "IsManual",
            table: "Shifts");

        migrationBuilder.DropColumn(
            name: "Revision",
            table: "Shifts");
    }
}
