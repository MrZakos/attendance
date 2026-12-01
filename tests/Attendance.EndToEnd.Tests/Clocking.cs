using System.Globalization;
using System.Net;
using System.Text.Json;
using Attendance.Domain.Identity;
using Microsoft.Data.SqlClient;

namespace Attendance.EndToEnd.Tests;

internal static class Clocking
{
    public const string In = "clock-in";
    public const string Out = "clock-out";
    public const string Status = "/api/v1/me/status";

    private const string OfEmployee =
        """
        JOIN [Employees] e ON e.[TenantId] = x.[TenantId] AND e.[Id] = x.[EmployeeId]
        JOIN [AspNetUsers] u ON u.[TenantId] = e.[TenantId] AND u.[Id] = e.[UserId]
        WHERE u.[UserName] = @name
        """;

    public static DateTimeOffset At(string value) => DateTimeOffset.Parse(value, CultureInfo.InvariantCulture);

    public static async Task<People.ClockingEmployee> NewEmployeeAsync(AppHostFixture fixture, string localName, CancellationToken cancellationToken)
    {
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        return await People.ClockingEmployeeAsync(fixture, company, localName, cancellationToken);
    }

    public static Task<JsonElement> ClockAtAsync(
        this AppHostFixture fixture,
        People.ClockingEmployee employee,
        string action,
        string localTime,
        HttpStatusCode expected,
        CancellationToken cancellationToken)
    {
        fixture.TimeSources.Answer(At(localTime));
        return ClockNowAsync(employee, action, expected, cancellationToken);
    }

    public static async Task<JsonElement> ClockNowAsync(People.ClockingEmployee employee, string action, HttpStatusCode expected, CancellationToken cancellationToken)
    {
        using var response = await employee.Browser.ClockAsync(action, Guid.NewGuid(), cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.ShouldBe(expected, body);
        return JsonSerializer.Deserialize<JsonElement>(body);
    }

    public static async Task<JsonElement> ReadAsync(this BrowserClient browser, string path, CancellationToken cancellationToken)
    {
        using var response = await browser.GetAsync(path, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        return JsonSerializer.Deserialize<JsonElement>(body);
    }

    public static Task<List<object[]>> ShiftsAsync(this AppHostFixture fixture, string signInName, CancellationToken cancellationToken) =>
        fixture.QueryAsync(
            $"SELECT x.[Status], x.[StartOrigin], x.[DurationTicks] FROM [Shifts] x {OfEmployee} ORDER BY x.[StartAt];",
            cancellationToken,
            new SqlParameter("@name", signInName));

    public static Task<List<object[]>> ClockEventsAsync(this AppHostFixture fixture, string signInName, CancellationToken cancellationToken) =>
        fixture.QueryAsync(
            $"SELECT x.[Kind], x.[Provider], x.[ServerSkewTicks], x.[ProviderResponse] FROM [ClockEvents] x {OfEmployee} ORDER BY x.[OccurredAt];",
            cancellationToken,
            new SqlParameter("@name", signInName));

    public static Task<List<object[]>> AuditAsync(this AppHostFixture fixture, TenantId company, string action, CancellationToken cancellationToken) =>
        fixture.QueryAsync(
            "SELECT [Data] FROM [AuditEvents] WHERE [TenantId] = @company AND [Action] = @action ORDER BY [At];",
            cancellationToken,
            new SqlParameter("@company", company.Value),
            new SqlParameter("@action", action));
}
