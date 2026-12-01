using System.Net;
using System.Text.Json;

namespace Attendance.EndToEnd.Tests;

internal static class Employees
{
    public const string Path = "/api/v1/employees";

    public static async Task<(Guid Id, string SignInName)> AddAsync(
        People.Company company,
        string personnelNumber,
        string localName,
        Guid? teamId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(company);

        using var response = await company.Admin.PostAsync(
            Path,
            new { personnelNumber, displayName = $"Name {personnelNumber}", localName, teamId },
            cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, body);
        var added = JsonSerializer.Deserialize<JsonElement>(body);
        return (added.GetProperty("employeeId").GetGuid(), added.GetProperty("signInName").GetString()!);
    }

    public static async Task<JsonElement> ReadAsync(People.Company company, string path, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(company);

        using var response = await company.Admin.GetAsync(path, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        return JsonSerializer.Deserialize<JsonElement>(body);
    }

    public static async Task<string> VersionAsync(People.Company company, Guid employee, CancellationToken cancellationToken) =>
        (await ReadAsync(company, $"{Path}/{employee}", cancellationToken)).GetProperty("version").GetString()!;

    public static Task<HttpResponseMessage> EditAsync(
        People.Company company,
        Guid employee,
        string displayName,
        Guid? teamId,
        string? version,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(company);

        return company.Admin.SendAsync(
            HttpMethod.Put,
            $"{Path}/{employee}",
            new { displayName, teamId },
            cancellationToken,
            ifMatch: version is null ? null : $"\"{version}\"");
    }
}
