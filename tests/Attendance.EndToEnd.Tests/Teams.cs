using System.Net;
using System.Text.Json;
using Microsoft.Data.SqlClient;

namespace Attendance.EndToEnd.Tests;

internal static class Teams
{
    public const string Path = "/api/v1/teams";

    public static async Task<(Guid Id, string Version)> CreateAsync(People.Company company, string name, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(company);

        using var response = await company.Admin.PostAsync(Path, new { name }, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, body);
        var team = JsonSerializer.Deserialize<JsonElement>(body);
        return (team.GetProperty("id").GetGuid(), team.GetProperty("version").GetString()!);
    }

    public static async Task<Guid> EmployeeIdAsync(this AppHostFixture fixture, string signInName, CancellationToken cancellationToken)
    {
        var rows = await fixture.QueryAsync(
            "SELECT e.[Id] FROM [Employees] e JOIN [AspNetUsers] u ON u.[TenantId] = e.[TenantId] AND u.[Id] = e.[UserId] WHERE u.[UserName] = @name;",
            cancellationToken,
            new SqlParameter("@name", signInName));
        return (Guid)rows.ShouldHaveSingleItem()[0];
    }

    public static async Task<bool> IsManagerAsync(this AppHostFixture fixture, string signInName, CancellationToken cancellationToken)
    {
        var rows = await fixture.QueryAsync(
            """
            SELECT COUNT(*) FROM [AspNetUserRoles] m
            JOIN [AspNetUsers] u ON u.[Id] = m.[UserId]
            JOIN [AspNetRoles] r ON r.[Id] = m.[RoleId]
            WHERE u.[UserName] = @name AND r.[Name] = N'Manager';
            """,
            cancellationToken,
            new SqlParameter("@name", signInName));
        return (int)rows.ShouldHaveSingleItem()[0] == 1;
    }
}
