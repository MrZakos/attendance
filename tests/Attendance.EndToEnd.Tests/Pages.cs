using System.Net;
using System.Text.Json;

namespace Attendance.EndToEnd.Tests;

internal static class Pages
{
    public static async Task<List<JsonElement>> AllAsync(BrowserClient client, string first, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(client);

        var items = new List<JsonElement>();
        string? next = first;
        while (next is not null)
        {
            using var response = await client.GetAsync(next, cancellationToken);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(cancellationToken));
            var page = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
            items.AddRange(page.GetProperty("items").EnumerateArray());
            next = page.GetProperty("next").GetString() is { } cursor ? $"{first}&after={Uri.EscapeDataString(cursor)}" : null;
            items.Count.ShouldBeLessThan(10);
        }

        return items;
    }

    public static async Task<List<JsonElement>> FirstAsync(BrowserClient client, string path, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(client);

        using var response = await client.GetAsync(path, cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(cancellationToken));
        var page = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        return [.. page.GetProperty("items").EnumerateArray()];
    }
}
