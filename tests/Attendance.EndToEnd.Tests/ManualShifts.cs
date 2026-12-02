using System.Net;
using System.Text.Json;

namespace Attendance.EndToEnd.Tests;

internal static class ManualShifts
{
    public const string Path = "/api/v1/attendance/shifts";
    public const string Reason = "Paper timesheet";

    public static Task<HttpResponseMessage> AddAsync(
        BrowserClient client,
        Guid employee,
        string start,
        string end,
        CancellationToken cancellationToken,
        Guid? key = null)
    {
        ArgumentNullException.ThrowIfNull(client);

        return client.SendAsync(HttpMethod.Post, Path, new { employeeId = employee, start, end, reason = Reason }, cancellationToken, idempotencyKey: key ?? Guid.NewGuid());
    }

    public static async Task<JsonElement> AddedAsync(BrowserClient client, Guid employee, string start, string end, CancellationToken cancellationToken)
    {
        using var response = await AddAsync(client, employee, start, end, cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(cancellationToken));
        return await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
    }

    public static Task<HttpResponseMessage> CorrectAsync(BrowserClient client, Guid shift, string? version, object body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(client);

        return client.SendAsync(
            HttpMethod.Patch,
            $"{Path}/{shift}",
            body,
            cancellationToken,
            ifMatch: version is null ? null : $"\"{version}\"",
            idempotencyKey: Guid.NewGuid());
    }

    public static Task<HttpResponseMessage> VoidAsync(BrowserClient client, Guid shift, string version, string reason, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(client);

        return client.SendAsync(
            HttpMethod.Post,
            $"{Path}/{shift}/void",
            new { reason },
            cancellationToken,
            ifMatch: $"\"{version}\"",
            idempotencyKey: Guid.NewGuid());
    }

    public static async Task<string?> CodeOf(Task<HttpResponseMessage> sending, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sending);

        using var response = await sending;
        return await BrowserClient.ProblemCodeAsync(response, cancellationToken);
    }

    public static async Task<HttpStatusCode> StatusOf(Task<HttpResponseMessage> sending)
    {
        ArgumentNullException.ThrowIfNull(sending);

        using var response = await sending;
        return response.StatusCode;
    }
}
