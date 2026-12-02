using Attendance.Application.Audit;
using Attendance.Application.Clocking;
using Attendance.Application.Jobs;
using Attendance.Domain.Employees;
using Attendance.Domain.Shifts;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Attendance.Infrastructure.Persistence;

internal static class SecurityMigrations
{
    private const string Schema = "security";
    private const string Policy = "[security].[TenantIsolation]";
    private const string Predicate = "[security].[TenantAccessPredicate]";
    public const string CompaniesForJobs = "[security].[CompaniesForJobs]";
    public const string FlagMissingClockOut = "[security].[FlagMissingClockOut]";
    public const string CompanyDirectory = "[security].[CompanyDirectory]";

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

    public static void CreateAppRole(this MigrationBuilder migrationBuilder) => migrationBuilder.CreateRole(DatabasePrincipals.AppRole);

    public static void GrantToAppRole(this MigrationBuilder migrationBuilder, string table, string permissions) =>
        migrationBuilder.GrantToRole(DatabasePrincipals.AppRole, table, permissions);

    public static void DropAppRole(this MigrationBuilder migrationBuilder) => migrationBuilder.DropRole(DatabasePrincipals.AppRole);

    public static void CreateRole(this MigrationBuilder migrationBuilder, string role) =>
        migrationBuilder.Sql($"CREATE ROLE [{role}];");

    public static void GrantToRole(this MigrationBuilder migrationBuilder, string role, string table, string permissions) =>
        migrationBuilder.Sql($"GRANT {permissions} ON [dbo].[{table}] TO [{role}];");

    public static void DropRole(this MigrationBuilder migrationBuilder, string role) =>
        migrationBuilder.Sql($"""
            DECLARE @removeMembers nvarchar(max) = N'';
            SELECT @removeMembers += N'ALTER ROLE [{role}] DROP MEMBER ' + QUOTENAME(USER_NAME([member_principal_id])) + N';'
            FROM sys.database_role_members
            WHERE [role_principal_id] = DATABASE_PRINCIPAL_ID(N'{role}');
            EXEC sys.sp_executesql @removeMembers;
            DROP ROLE [{role}];
            """);

    public static void AddJobProcedures(this MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql($"ALTER AUTHORIZATION ON SCHEMA::[{Schema}] TO [dbo];");
        migrationBuilder.Sql($"""
            CREATE PROCEDURE {CompaniesForJobs}
            WITH EXECUTE AS OWNER
            AS
            SET NOCOUNT ON;
            SELECT [Id] FROM [dbo].[{TenantTables.CompaniesTable}] ORDER BY [Id];
            """);
        migrationBuilder.Sql($"""
            CREATE PROCEDURE {FlagMissingClockOut}
                @Company uniqueidentifier,
                @Shift uniqueidentifier,
                @Audit uniqueidentifier,
                @Reason varchar(20) OUTPUT
            WITH EXECUTE AS OWNER
            AS
            SET NOCOUNT ON;
            SET XACT_ABORT ON;
            DECLARE @now datetimeoffset(7) = TODATETIMEOFFSET(SYSUTCDATETIME(), 0);
            SET @Reason = NULL;
            BEGIN TRANSACTION;
            UPDATE [s]
            SET @Reason = CASE WHEN [e].[Status] = {(byte)EmployeeStatus.Inactive} THEN '{SweepReasons.EmployeeInactive}' ELSE '{SweepReasons.MissingClockOut}' END,
                [s].[Status] = {(byte)ShiftStatus.MissingClockOut},
                [s].[Revision] = [s].[Revision] + 1
            FROM [dbo].[Shifts] AS [s]
            JOIN [dbo].[Employees] AS [e] ON [e].[TenantId] = [s].[TenantId] AND [e].[Id] = [s].[EmployeeId]
            JOIN [dbo].[{TenantTables.CompaniesTable}] AS [t] ON [t].[Id] = [s].[TenantId]
            WHERE [s].[TenantId] = @Company AND [s].[Id] = @Shift AND [s].[Status] = {(byte)ShiftStatus.Open}
                AND ([e].[Status] = {(byte)EmployeeStatus.Inactive}
                    OR [s].[StartAt] < DATEADD(second, -([t].[MissingClockOutLimitTicks] / {TimeSpan.TicksPerSecond} + {(int)ClockRules.Tolerance.TotalSeconds}), @now));
            IF @@ROWCOUNT = 1
                INSERT INTO [dbo].[AuditEvents] ([Id], [TenantId], [At], [Actor], [Action], [Entity], [Data], [CorrelationId])
                VALUES (
                    @Audit,
                    @Company,
                    @now,
                    N'{AuditActors.System(JobNames.MissingClockOutSweep)}',
                    'shift.flagged',
                    N'Shift/' + LOWER(REPLACE(CONVERT(nvarchar(36), @Shift), N'-', N'')),
                    JSON_OBJECT('Reason': @Reason, 'FlaggedAt': @now, 'AttendanceTime': CAST(0 AS bit)),
                    NULL);
            COMMIT TRANSACTION;
            """);
        migrationBuilder.Sql($"GRANT EXECUTE ON OBJECT::{CompaniesForJobs} TO [{DatabasePrincipals.JobsRole}];");
        migrationBuilder.Sql($"GRANT EXECUTE ON OBJECT::{FlagMissingClockOut} TO [{DatabasePrincipals.JobsRole}];");
    }

    public static void DropJobProcedures(this MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql($"DROP PROCEDURE {FlagMissingClockOut};");
        migrationBuilder.Sql($"DROP PROCEDURE {CompaniesForJobs};");
    }

    public static void AddCompanyDirectory(this MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql($"""
            CREATE PROCEDURE {CompanyDirectory}
            WITH EXECUTE AS OWNER
            AS
            SET NOCOUNT ON;
            SELECT [Id], [Code], [Name], [Status], [TimeZoneId] FROM [dbo].[{TenantTables.CompaniesTable}] ORDER BY [Name], [Id];
            """);
        migrationBuilder.Sql($"GRANT EXECUTE ON OBJECT::{CompanyDirectory} TO [{DatabasePrincipals.AppRole}];");
    }

    public static void DropCompanyDirectory(this MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql($"DROP PROCEDURE {CompanyDirectory};");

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
