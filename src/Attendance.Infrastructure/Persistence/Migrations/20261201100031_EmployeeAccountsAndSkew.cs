using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Attendance.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261201100031_EmployeeAccountsAndSkew : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "UserId",
            table: "Employees",
            type: "uniqueidentifier",
            nullable: false,
            defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

        migrationBuilder.AddColumn<long>(
            name: "ServerSkewTicks",
            table: "ClockEvents",
            type: "bigint",
            nullable: false,
            defaultValue: 0L);

        migrationBuilder.CreateIndex(
            name: "UX_Employees_UserId",
            table: "Employees",
            columns: new[] { "TenantId", "UserId" },
            unique: true)
            .Annotation("SqlServer:Include", new[] { "Status" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "UX_Employees_UserId",
            table: "Employees");

        migrationBuilder.DropColumn(
            name: "UserId",
            table: "Employees");

        migrationBuilder.DropColumn(
            name: "ServerSkewTicks",
            table: "ClockEvents");
    }
}
