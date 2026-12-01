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
            .SelectMany(AddedPredicates)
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

    public static void AddToTenantIsolation(this MigrationBuilder migrationBuilder, params string[] tables) =>
        migrationBuilder.Sql($"""
            ALTER SECURITY POLICY {Policy}
            {string.Join("," + Environment.NewLine, tables.SelectMany(AddedPredicates))};
            """);

    public static void RemoveFromTenantIsolation(this MigrationBuilder migrationBuilder, params string[] tables) =>
        migrationBuilder.Sql($"""
            ALTER SECURITY POLICY {Policy}
            {string.Join("," + Environment.NewLine, tables.SelectMany(DroppedPredicates))};
            """);

    public static void AddCompanyRowBlockPredicates(this MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql($"""
            ALTER SECURITY POLICY {Policy}
            ADD BLOCK PREDICATE {Predicate}([Id]) ON [dbo].[{TenantTables.CompaniesTable}] AFTER INSERT,
            ADD BLOCK PREDICATE {Predicate}([Id]) ON [dbo].[{TenantTables.CompaniesTable}] AFTER UPDATE;
            """);

    public static void DropCompanyRowBlockPredicates(this MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql($"""
            ALTER SECURITY POLICY {Policy}
            DROP BLOCK PREDICATE ON [dbo].[{TenantTables.CompaniesTable}] AFTER INSERT,
            DROP BLOCK PREDICATE ON [dbo].[{TenantTables.CompaniesTable}] AFTER UPDATE;
            """);

    private static string[] AddedPredicates(string table) =>
    [
        $"ADD FILTER PREDICATE {Predicate}([{TenantTables.TenantIdColumn}]) ON [dbo].[{table}]",
        $"ADD BLOCK PREDICATE {Predicate}([{TenantTables.TenantIdColumn}]) ON [dbo].[{table}] AFTER INSERT",
        $"ADD BLOCK PREDICATE {Predicate}([{TenantTables.TenantIdColumn}]) ON [dbo].[{table}] AFTER UPDATE",
    ];

    private static string[] DroppedPredicates(string table) =>
    [
        $"DROP FILTER PREDICATE ON [dbo].[{table}]",
        $"DROP BLOCK PREDICATE ON [dbo].[{table}] AFTER INSERT",
        $"DROP BLOCK PREDICATE ON [dbo].[{table}] AFTER UPDATE",
    ];

    public static void RevokeFromAppRole(this MigrationBuilder migrationBuilder, string table, string permissions) =>
        migrationBuilder.Sql($"REVOKE {permissions} ON [dbo].[{table}] FROM [{DatabasePrincipals.AppRole}];");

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

    public static void UseRowVersionedReads(this MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql(
            """
            IF EXISTS (SELECT 1 FROM sys.databases WHERE [database_id] = DB_ID() AND [is_read_committed_snapshot_on] = 0)
                ALTER DATABASE CURRENT SET READ_COMMITTED_SNAPSHOT ON WITH ROLLBACK IMMEDIATE;
            """,
            suppressTransaction: true);

    public static void UseLockingReads(this MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("ALTER DATABASE CURRENT SET READ_COMMITTED_SNAPSHOT OFF WITH ROLLBACK IMMEDIATE;", suppressTransaction: true);
}
