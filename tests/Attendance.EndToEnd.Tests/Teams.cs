using System.Net;
using System.Text.Json;
using Microsoft.Data.SqlClient;

namespace Attendance.EndToEnd.Tests;

internal static class Teams
{
    public const string Path = "/api/v1/teams";

    private const string OfEmployee =
        "FROM [Employees] e JOIN [AspNetUsers] u ON u.[TenantId] = e.[TenantId] AND u.[Id] = e.[UserId] WHERE u.[UserName] = @name";

    public static async Task<(Guid Id, string Version)> CreateAsync(People.Company company, string name, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(company);

        using var response = await company.Admin.PostAsync(Path, new { name }, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, body);
        var team = JsonSerializer.Deserialize<JsonElement>(body);
        return (team.GetProperty("id").GetGuid(), team.GetProperty("version").GetString()!);
    }

    public static Task<HttpResponseMessage> SetManagersAsync(
        People.Company company,
        Guid team,
        string version,
        Guid[] employeeIds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(company);

        return company.Admin.SendAsync(HttpMethod.Put, $"{Path}/{team}/managers", new { employeeIds }, cancellationToken, ifMatch: $"\"{version}\"");
    }

    public static async Task<string> VersionAsync(People.Company company, Guid team, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(company);

        using var response = await company.Admin.GetAsync(Path, cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var teams = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        return teams.EnumerateArray().Single(entry => entry.GetProperty("id").GetGuid() == team).GetProperty("version").GetString()!;
    }

    public static async Task<Guid> EmployeeIdAsync(this AppHostFixture fixture, string signInName, CancellationToken cancellationToken) =>
        (Guid)(await fixture.QueryAsync($"SELECT e.[Id] {OfEmployee};", cancellationToken, new SqlParameter("@name", signInName))).ShouldHaveSingleItem()[0];

    public static async Task<Guid?> TeamOfAsync(this AppHostFixture fixture, string signInName, CancellationToken cancellationToken) =>
        (await fixture.QueryAsync($"SELECT e.[TeamId] {OfEmployee};", cancellationToken, new SqlParameter("@name", signInName))).ShouldHaveSingleItem()[0] as Guid?;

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

    public static Task GrantManagerRoleAsync(this AppHostFixture fixture, string signInName, CancellationToken cancellationToken) =>
        fixture.ExecuteAsync(
            """
            INSERT INTO [AspNetUserRoles] ([UserId], [RoleId])
            SELECT u.[Id], r.[Id] FROM [AspNetUsers] u CROSS JOIN [AspNetRoles] r
            WHERE u.[UserName] = @name AND r.[Name] = N'Manager';
            """,
            cancellationToken,
            new SqlParameter("@name", signInName));
}
