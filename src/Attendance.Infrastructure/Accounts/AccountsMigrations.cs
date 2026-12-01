using Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Attendance.Infrastructure.Accounts;

internal static class AccountsMigrations
{
    public static readonly IReadOnlyDictionary<string, string> AppRoleGrants = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["AspNetUsers"] = "SELECT, INSERT, UPDATE",
        ["AspNetRoles"] = "SELECT",
        ["AspNetUserRoles"] = "SELECT, INSERT, DELETE",
        ["AspNetUserClaims"] = "SELECT",
        ["AspNetRoleClaims"] = "SELECT",
        ["AspNetUserLogins"] = "SELECT",
        ["AspNetUserTokens"] = "SELECT, INSERT, UPDATE, DELETE",
        ["AspNetUserPasskeys"] = "SELECT, INSERT, UPDATE, DELETE",
        ["ActivationCodes"] = "SELECT, INSERT, UPDATE",
        ["AuthSessions"] = "SELECT, INSERT, UPDATE, DELETE",
        ["PlatformAuditEvents"] = "SELECT, INSERT",
        ["DataProtectionKeys"] = "SELECT, INSERT",
    };

    public static void GrantAccountsToAppRole(this MigrationBuilder migrationBuilder)
    {
        foreach (var (table, permissions) in AppRoleGrants)
        {
            migrationBuilder.GrantToAppRole(table, permissions);
        }
    }

    public static void FreezeAccountCompanies(this MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql($"DENY UPDATE ON [dbo].[AspNetUsers] ([TenantId]) TO [{DatabasePrincipals.AppRole}];");

    public static void LinkUsersToCompanies(this MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql(
            $"ALTER TABLE [dbo].[AspNetUsers] ADD CONSTRAINT [FK_AspNetUsers_Tenants_TenantId] FOREIGN KEY ([TenantId]) REFERENCES [dbo].[{TenantTables.CompaniesTable}] ([Id]);");

    public static void UnlinkUsersFromCompanies(this MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("ALTER TABLE [dbo].[AspNetUsers] DROP CONSTRAINT [FK_AspNetUsers_Tenants_TenantId];");
}
