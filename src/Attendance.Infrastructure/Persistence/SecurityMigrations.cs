using Microsoft.EntityFrameworkCore.Migrations;

namespace Attendance.Infrastructure.Persistence;

internal static class SecurityMigrations
{
    private const string Schema = "security";
    private const string Policy = "[security].[TenantIsolation]";
    private const string Predicate = "[security].[TenantAccessPredicate]";

    public static void AddTenantIsolation(this MigrationBuilder migrationBuilder, params string[] tables)
    {
        migrationBuilder.EnsureSchema(Schema);
        migrationBuilder.Sql($"""
            CREATE FUNCTION {Predicate}(@TenantId uniqueidentifier)
            RETURNS TABLE
            WITH SCHEMABINDING
            AS
            RETURN SELECT 1 AS [Allowed]
            WHERE @TenantId = CAST(SESSION_CONTEXT(N'TenantId') AS uniqueidentifier)
                OR USER_NAME() = N'dbo';
            """);

        var predicates = tables
            .SelectMany(table => new[]
            {
                $"ADD FILTER PREDICATE {Predicate}([{TenantTables.TenantIdColumn}]) ON [dbo].[{table}]",
                $"ADD BLOCK PREDICATE {Predicate}([{TenantTables.TenantIdColumn}]) ON [dbo].[{table}] AFTER INSERT",
                $"ADD BLOCK PREDICATE {Predicate}([{TenantTables.TenantIdColumn}]) ON [dbo].[{table}] AFTER UPDATE",
            })
            .Prepend($"ADD FILTER PREDICATE {Predicate}([Id]) ON [dbo].[{TenantTables.CompaniesTable}]");
        migrationBuilder.Sql($"""
            CREATE SECURITY POLICY {Policy}
            {string.Join("," + Environment.NewLine, predicates)}
            WITH (STATE = ON, SCHEMABINDING = ON);
            """);
    }

    public static void DropTenantIsolation(this MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql($"DROP SECURITY POLICY {Policy};");
        migrationBuilder.Sql($"DROP FUNCTION {Predicate};");
        migrationBuilder.Sql($"DROP SCHEMA [{Schema}];");
    }

    public static void CreateAppRole(this MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql($"CREATE ROLE [{DatabasePrincipals.AppRole}];");

    public static void GrantToAppRole(this MigrationBuilder migrationBuilder, string table, string permissions) =>
        migrationBuilder.Sql($"GRANT {permissions} ON [dbo].[{table}] TO [{DatabasePrincipals.AppRole}];");

    public static void DropAppRole(this MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql($"""
            DECLARE @removeMembers nvarchar(max) = N'';
            SELECT @removeMembers += N'ALTER ROLE [{DatabasePrincipals.AppRole}] DROP MEMBER ' + QUOTENAME(USER_NAME([member_principal_id])) + N';'
            FROM sys.database_role_members
            WHERE [role_principal_id] = DATABASE_PRINCIPAL_ID(N'{DatabasePrincipals.AppRole}');
            EXEC sys.sp_executesql @removeMembers;
            DROP ROLE [{DatabasePrincipals.AppRole}];
            """);

    public static void UseSerialPlans(this MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("ALTER DATABASE SCOPED CONFIGURATION SET MAXDOP = 1;", suppressTransaction: true);

    public static void UseDefaultParallelism(this MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("ALTER DATABASE SCOPED CONFIGURATION SET MAXDOP = 0;", suppressTransaction: true);
}
