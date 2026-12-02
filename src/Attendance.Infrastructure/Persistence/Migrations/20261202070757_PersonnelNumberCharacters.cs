using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Attendance.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261202070757_PersonnelNumberCharacters : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddCheckConstraint(
            name: "CK_Employees_PersonnelNumber",
            table: "Employees",
            sql: "[PersonnelNumber] COLLATE Latin1_General_BIN2 NOT LIKE '%[^._/A-Za-z0-9-]%' AND [PersonnelNumber] COLLATE Latin1_General_BIN2 LIKE '%[A-Za-z0-9]%'");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_Employees_PersonnelNumber",
            table: "Employees");
    }
}
