using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Attendance.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261201071428_CompanyCodesAndMfaRule : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Code",
            table: "Tenants",
            type: "varchar(30)",
            unicode: false,
            maxLength: 30,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<bool>(
            name: "RequireEmployeeMfa",
            table: "Tenants",
            type: "bit",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateIndex(
            name: "UX_Tenants_Code",
            table: "Tenants",
            column: "Code",
            unique: true);

        migrationBuilder.AddCheckConstraint(
            name: "CK_Tenants_Code",
            table: "Tenants",
            sql: "LEN([Code]) >= 2 AND LEFT([Code], 1) <> '-' AND [Code] COLLATE Latin1_General_BIN2 NOT LIKE '%[^a-z0-9-]%' AND [Code] <> 'platform'");

        migrationBuilder.AddCompanyRowBlockPredicates();
        migrationBuilder.GrantToAppRole("Tenants", "INSERT, UPDATE");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCompanyRowBlockPredicates();
        migrationBuilder.RevokeFromAppRole("Tenants", "INSERT, UPDATE");

        migrationBuilder.DropIndex(
            name: "UX_Tenants_Code",
            table: "Tenants");

        migrationBuilder.DropCheckConstraint(
            name: "CK_Tenants_Code",
            table: "Tenants");

        migrationBuilder.DropColumn(
            name: "Code",
            table: "Tenants");

        migrationBuilder.DropColumn(
            name: "RequireEmployeeMfa",
            table: "Tenants");
    }
}
