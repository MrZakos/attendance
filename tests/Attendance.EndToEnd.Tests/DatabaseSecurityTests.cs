using System.Data;
using Microsoft.Data.SqlClient;

namespace Attendance.EndToEnd.Tests;

public sealed class DatabaseSecurityTests(AppHostFixture fixture)
{
    private static readonly string[] TablesWithoutACompanyColumn =
    [
        "Tenants",
        "__EFMigrationsHistory",
        "__AccountsMigrationsHistory",
        "AspNetRoles",
        "AspNetRoleClaims",
        "AspNetUserClaims",
        "AspNetUserLogins",
        "AspNetUserRoles",
        "AspNetUserTokens",
        "AspNetUserPasskeys",
        "ActivationCodes",
        "AuthSessions",
        "PlatformAuditEvents",
        "DataProtectionKeys",
    ];

    private static readonly string[] GlobalTablesWithACompanyColumn = ["AspNetUsers"];

    private static readonly Dictionary<string, string[]> AccountsGrants = new(StringComparer.Ordinal)
    {
        ["AspNetUsers"] = ["INSERT", "SELECT", "UPDATE"],
        ["AspNetRoles"] = ["SELECT"],
        ["AspNetUserRoles"] = ["DELETE", "INSERT", "SELECT"],
        ["AspNetUserClaims"] = ["SELECT"],
        ["AspNetRoleClaims"] = ["SELECT"],
        ["AspNetUserLogins"] = ["SELECT"],
        ["AspNetUserTokens"] = ["DELETE", "INSERT", "SELECT", "UPDATE"],
        ["AspNetUserPasskeys"] = ["DELETE", "INSERT", "SELECT", "UPDATE"],
        ["ActivationCodes"] = ["INSERT", "SELECT", "UPDATE"],
        ["AuthSessions"] = ["DELETE", "INSERT", "SELECT", "UPDATE"],
        ["PlatformAuditEvents"] = ["INSERT", "SELECT"],
        ["DataProtectionKeys"] = ["INSERT", "SELECT"],
        ["Tenants"] = ["INSERT", "SELECT", "UPDATE"],
    };

    private static readonly Dictionary<string, string[]> CompanyGrants = new(StringComparer.Ordinal)
    {
        ["Employees"] = ["INSERT", "SELECT", "UPDATE"],
        ["Shifts"] = ["INSERT", "SELECT", "UPDATE"],
        ["ClockEvents"] = ["INSERT", "SELECT"],
        ["ShiftCorrections"] = ["INSERT", "SELECT"],
        ["AuditEvents"] = ["INSERT", "SELECT"],
        ["IdempotencyKeys"] = ["DELETE", "INSERT", "SELECT", "UPDATE"],
        ["Teams"] = ["INSERT", "SELECT", "UPDATE"],
        ["TeamManagers"] = ["DELETE", "INSERT", "SELECT"],
    };

    [Fact]
    public async Task EveryCompanyTableHasAFilterAndBothBlockPredicates()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var tables = await fixture.QueryAsync(
            """
            SELECT t.[name],
                (SELECT COUNT(*) FROM sys.security_predicates p
                    JOIN sys.security_policies s ON s.[object_id] = p.[object_id]
                    WHERE p.[target_object_id] = t.[object_id] AND s.[name] = N'TenantIsolation' AND s.[is_enabled] = 1
                        AND p.[predicate_type_desc] = N'FILTER'),
                (SELECT COUNT(*) FROM sys.security_predicates p
                    JOIN sys.security_policies s ON s.[object_id] = p.[object_id]
                    WHERE p.[target_object_id] = t.[object_id] AND s.[name] = N'TenantIsolation' AND s.[is_enabled] = 1
                        AND p.[predicate_type_desc] = N'BLOCK' AND p.[operation_desc] = N'AFTER INSERT'),
                (SELECT COUNT(*) FROM sys.security_predicates p
                    JOIN sys.security_policies s ON s.[object_id] = p.[object_id]
                    WHERE p.[target_object_id] = t.[object_id] AND s.[name] = N'TenantIsolation' AND s.[is_enabled] = 1
                        AND p.[predicate_type_desc] = N'BLOCK' AND p.[operation_desc] = N'AFTER UPDATE')
            FROM sys.tables t
            WHERE EXISTS (SELECT 1 FROM sys.columns c WHERE c.[object_id] = t.[object_id] AND c.[name] = N'TenantId');
            """,
            cancellationToken);

        var companyTables = tables.Where(table => !GlobalTablesWithACompanyColumn.Contains((string)table[0], StringComparer.Ordinal)).ToList();
        var globalTables = tables.Where(table => GlobalTablesWithACompanyColumn.Contains((string)table[0], StringComparer.Ordinal)).ToList();
        companyTables.Count.ShouldBeGreaterThanOrEqualTo(5);
        companyTables.ShouldAllBe(table => (int)table[1] == 1 && (int)table[2] == 1 && (int)table[3] == 1);
        globalTables.Select(table => (string)table[0]).ShouldBe(GlobalTablesWithACompanyColumn);
        globalTables.ShouldAllBe(table => (int)table[1] == 0 && (int)table[2] == 0 && (int)table[3] == 0);
    }

    [Fact]
    public async Task EveryTableWithoutACompanyColumnIsKnown()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var tables = await fixture.QueryAsync(
            """
            SELECT t.[name] FROM sys.tables t
            WHERE NOT EXISTS (SELECT 1 FROM sys.columns c WHERE c.[object_id] = t.[object_id] AND c.[name] = N'TenantId');
            """,
            cancellationToken);

        tables.Select(table => (string)table[0]).ShouldBe(TablesWithoutACompanyColumn, ignoreOrder: true);
    }

    [Fact]
    public async Task CompaniesTableIsFilteredToTheSessionCompany()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var filters = await fixture.QueryAsync(
            """
            SELECT p.[predicate_type_desc] + ISNULL(N' ' + p.[operation_desc], N''), p.[predicate_definition] FROM sys.security_predicates p
                JOIN sys.security_policies s ON s.[object_id] = p.[object_id]
            WHERE p.[target_object_id] = OBJECT_ID(N'dbo.Tenants') AND s.[name] = N'TenantIsolation' AND s.[is_enabled] = 1;
            """,
            cancellationToken);

        filters.Select(row => (string)row[0]).ShouldBe(["FILTER", "BLOCK AFTER INSERT", "BLOCK AFTER UPDATE"], ignoreOrder: true);
        filters.ShouldAllBe(row => ((string)row[1]).Contains("[Id]", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ApiRoleHasExactlyThePlannedRightsOnGlobalTables()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var grants = await fixture.QueryAsync(
            """
            SELECT OBJECT_NAME(p.[major_id]), p.[permission_name] FROM sys.database_permissions p
            WHERE p.[grantee_principal_id] = DATABASE_PRINCIPAL_ID(N'attendance_app') AND p.[class] = 1 AND p.[state] = 'G';
            """,
            cancellationToken);
        var byTable = grants
            .GroupBy(row => (string)row[0], StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Select(row => (string)row[1]).Order(StringComparer.Ordinal).ToArray(), StringComparer.Ordinal);

        foreach (var (table, expected) in AccountsGrants.Concat(CompanyGrants))
        {
            byTable.ShouldContainKey(table);
            byTable[table].ShouldBe(expected, table);
        }

        byTable.Keys.Where(table => !AccountsGrants.ContainsKey(table) && !CompanyGrants.ContainsKey(table)).ShouldBeEmpty();

        byTable.ShouldNotContainKey("__AccountsMigrationsHistory");
        byTable.ShouldNotContainKey("__EFMigrationsHistory");
    }

    [Fact]
    public async Task ApiRoleCannotMoveAnAccountToAnotherCompany()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var connection = new SqlConnection(fixture.ApiConnectionString());
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "UPDATE [dbo].[AspNetUsers] SET [TenantId] = [TenantId] WHERE 1 = 0;";

        var refused = await Should.ThrowAsync<SqlException>(() => command.ExecuteNonQueryAsync(cancellationToken));

        refused.Number.ShouldBe(230);
    }

    [Fact]
    public async Task ReadsUseRowVersionsAsOnAzureSql()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var snapshot = await fixture.QueryAsync(
            "SELECT CAST([is_read_committed_snapshot_on] AS int) FROM sys.databases WHERE [database_id] = DB_ID();",
            cancellationToken);

        snapshot.ShouldHaveSingleItem()[0].ShouldBe(1);
    }

    [Fact]
    public async Task DatabaseRunsSerialPlansSoSessionContextStaysReliable()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var maxDop = await fixture.QueryAsync(
            "SELECT CAST([value] AS int) FROM sys.database_scoped_configurations WHERE [name] = N'MAXDOP';",
            cancellationToken);

        maxDop.ShouldHaveSingleItem()[0].ShouldBe(1);
    }

    [Fact]
    public async Task JobsRoleHasExactlyThePlannedRights()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var grants = await fixture.QueryAsync(
            """
            SELECT OBJECT_SCHEMA_NAME(p.[major_id]) + N'.' + OBJECT_NAME(p.[major_id]) + N' ' + p.[permission_name] + ISNULL(N' ' + COL_NAME(p.[major_id], NULLIF(p.[minor_id], 0)), N'')
            FROM sys.database_permissions p
            WHERE p.[grantee_principal_id] = DATABASE_PRINCIPAL_ID(N'attendance_jobs') AND p.[class] = 1 AND p.[state] = 'G';
            """,
            cancellationToken);

        grants.Select(row => (string)row[0]).Order(StringComparer.Ordinal).ShouldBe(
        [
            "dbo.AuditEvents INSERT",
            "dbo.Employees SELECT Id",
            "dbo.Employees SELECT Status",
            "dbo.Employees SELECT TenantId",
            "dbo.IdempotencyKeys DELETE",
            "dbo.IdempotencyKeys SELECT ExpiresAtUtc",
            "dbo.IdempotencyKeys SELECT TenantId",
            "dbo.Shifts SELECT",
            "dbo.Shifts UPDATE Revision",
            "dbo.Shifts UPDATE Status",
            "dbo.Tenants SELECT",
            "security.CompaniesForJobs EXECUTE",
        ]);
    }

    [Fact]
    public async Task OnlyTheCompanyListRunsAsAnotherPrincipal()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var modules = await fixture.QueryAsync(
            "SELECT OBJECT_SCHEMA_NAME([object_id]) + N'.' + OBJECT_NAME([object_id]) FROM sys.sql_modules WHERE [execute_as_principal_id] IS NOT NULL;",
            cancellationToken);
        var owner = await fixture.QueryAsync("SELECT USER_NAME([principal_id]) FROM sys.schemas WHERE [name] = N'security';", cancellationToken);

        modules.Select(row => (string)row[0]).ShouldBe(["security.CompaniesForJobs"]);
        owner.ShouldHaveSingleItem()[0].ShouldBe("dbo");
    }

    [Fact]
    public async Task WorkerLoginListsCompaniesOnlyThroughTheProcedureAndCannotSetAnEndTime()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var platform = await fixture.OperatorAsync(cancellationToken);
        var (active, _) = await People.NewCompanyAsync(platform, cancellationToken);
        var (suspended, _) = await People.NewCompanyAsync(platform, cancellationToken);
        await fixture.ExecuteAsync("UPDATE [dbo].[Tenants] SET [Status] = 1 WHERE [Id] = @company;", cancellationToken, new SqlParameter("@company", suspended));
        await using var connection = new SqlConnection(fixture.WorkerConnectionString());
        await connection.OpenAsync(cancellationToken);

        await using (var roles = connection.CreateCommand())
        {
            roles.CommandText = "SELECT IS_ROLEMEMBER(N'db_owner'), IS_ROLEMEMBER(N'attendance_app'), IS_ROLEMEMBER(N'attendance_jobs'), USER_NAME();";
            await using var reader = await roles.ExecuteReaderAsync(cancellationToken);
            (await reader.ReadAsync(cancellationToken)).ShouldBeTrue();
            (reader.GetInt32(0), reader.GetInt32(1), reader.GetInt32(2), reader.GetString(3)).ShouldBe((0, 0, 1, AppHostFixture.WorkerLogin));
        }

        await using (var direct = connection.CreateCommand())
        {
            direct.CommandText = "SELECT COUNT(*) FROM [dbo].[Tenants];";
            ((int)(await direct.ExecuteScalarAsync(cancellationToken))!).ShouldBe(0);
        }

        var listed = new List<Guid>();
        await using (var procedure = connection.CreateCommand())
        {
            procedure.CommandText = "[security].[CompaniesForJobs]";
            procedure.CommandType = CommandType.StoredProcedure;
            await using var reader = await procedure.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                listed.Add(reader.GetGuid(0));
            }
        }

        listed.ShouldContain(active);
        listed.ShouldContain(suspended);
        await using var endTime = connection.CreateCommand();
        endTime.CommandText = "UPDATE [dbo].[Shifts] SET [EndAt] = [StartAt] WHERE 1 = 0;";
        (await Should.ThrowAsync<SqlException>(() => endTime.ExecuteNonQueryAsync(cancellationToken))).Number.ShouldBe(AdminSql.ColumnPermissionDenied);
    }

    [Fact]
    public async Task ApiLoginIsNeitherOwnerNorAbleToChangeTheSchema()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var connection = new SqlConnection(fixture.ApiConnectionString());
        await connection.OpenAsync(cancellationToken);

        await using var owner = connection.CreateCommand();
        owner.CommandText = "SELECT IS_ROLEMEMBER(N'db_owner'), USER_NAME();";
        await using (var reader = await owner.ExecuteReaderAsync(cancellationToken))
        {
            (await reader.ReadAsync(cancellationToken)).ShouldBeTrue();
            reader.GetInt32(0).ShouldBe(0);
            reader.GetString(1).ShouldBe(AppHostFixture.ApiLogin);
        }

        await using var createTable = connection.CreateCommand();
        createTable.CommandText = "CREATE TABLE [dbo].[Intruder] ([Id] int NOT NULL);";
        var failure = await Should.ThrowAsync<SqlException>(() => createTable.ExecuteNonQueryAsync(cancellationToken));

        failure.Number.ShouldBe(AdminSql.CreateTablePermissionDenied);
    }
}
