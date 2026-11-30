using Microsoft.Data.SqlClient;

namespace Attendance.EndToEnd.Tests;

public sealed class DatabaseSecurityTests(AppHostFixture fixture)
{
    private static readonly string[] TablesWithoutACompanyColumn = ["Tenants", "__EFMigrationsHistory"];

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

        tables.Count.ShouldBeGreaterThanOrEqualTo(5);
        tables.ShouldAllBe(table => (int)table[1] == 1 && (int)table[2] == 1 && (int)table[3] == 1);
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
            SELECT p.[predicate_definition] FROM sys.security_predicates p
                JOIN sys.security_policies s ON s.[object_id] = p.[object_id]
            WHERE p.[target_object_id] = OBJECT_ID(N'dbo.Tenants') AND s.[name] = N'TenantIsolation' AND s.[is_enabled] = 1
                AND p.[predicate_type_desc] = N'FILTER';
            """,
            cancellationToken);

        ((string)filters.ShouldHaveSingleItem()[0]).ShouldContain("[Id]");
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
