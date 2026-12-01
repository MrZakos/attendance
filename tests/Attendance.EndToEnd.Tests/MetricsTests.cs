using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Attendance.EndToEnd.Tests;

[Collection(SerialClocking.Name)]
public sealed class MetricsTests
{
    private const string RecordedClockIns = "sum(attendance_clock_actions_total{action=\"clock-in\",outcome=\"recorded\"})";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan ExportSettles = TimeSpan.FromSeconds(3);
    private readonly AppHostFixture _fixture;

    public MetricsTests(AppHostFixture fixture)
    {
        _fixture = fixture;
        fixture.TimeSources.Reset();
    }

    [Fact]
    public async Task EachClockActionIsCountedOnce()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var employee = await Clocking.NewEmployeeAsync(_fixture, "mira", cancellationToken);
        var before = await SettledValueAsync(RecordedClockIns, cancellationToken);

        await Clocking.ClockNowAsync(employee, Clocking.In, HttpStatusCode.Created, cancellationToken);

        var deadline = DateTimeOffset.UtcNow + Patience;
        while (await ValueAsync(RecordedClockIns, cancellationToken) == before && DateTimeOffset.UtcNow < deadline)
        {
            await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
        }

        (await SettledValueAsync(RecordedClockIns, cancellationToken) - before).ShouldBe(1);
    }

    [Fact]
    public async Task EveryDashboardPanelShowsData()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var employee = await Clocking.NewEmployeeAsync(_fixture, "rapid", cancellationToken);
        for (var attempt = 0; attempt <= AppHostFixture.ClockActionsPerUserPerMinute; attempt++)
        {
            using var response = await employee.Browser.ClockAsync(Clocking.In, Guid.NewGuid(), cancellationToken);
        }

        var dashboard = JsonNode.Parse(await File.ReadAllTextAsync(RepositoryFiles.PathOf("src", "Attendance.AppHost", "observability", "grafana", "dashboards", "attendance.json"), cancellationToken))!;
        foreach (var target in dashboard["panels"]!.AsArray().SelectMany(panel => panel!["targets"]!.AsArray()))
        {
            var query = (string)target!["expr"]!;
            (await SeriesAsync(query, cancellationToken)).ShouldBeGreaterThan(0, query);
        }
    }

    [Fact]
    public async Task GrafanaShowsTheDashboardFromPrometheus()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var grafana = new HttpClient { BaseAddress = _fixture.GrafanaAddress };

        using var search = await grafana.GetAsync(new Uri("/api/search?query=Attendance%20core%20metrics", UriKind.Relative), cancellationToken);
        using var health = await grafana.SendAsync(AsAdmin(HttpMethod.Get, "/api/datasources/uid/prometheus/health"), cancellationToken);

        search.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await search.Content.ReadFromJsonAsync<JsonElement>(cancellationToken)).EnumerateArray()
            .Select(found => found.GetProperty("title").GetString())
            .Contains("Attendance core metrics", StringComparer.Ordinal)
            .ShouldBeTrue();
        health.StatusCode.ShouldBe(HttpStatusCode.OK, await health.Content.ReadAsStringAsync(cancellationToken));
        (await health.Content.ReadFromJsonAsync<JsonElement>(cancellationToken)).GetProperty("status").GetString().ShouldBe("OK");
    }

    private HttpRequestMessage AsAdmin(HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes($"admin:{_fixture.GrafanaAdminPassword}")));
        return request;
    }

    private async Task<double> SettledValueAsync(string query, CancellationToken cancellationToken)
    {
        var current = await ValueAsync(query, cancellationToken);
        while (true)
        {
            await Task.Delay(ExportSettles, cancellationToken);
            var next = await ValueAsync(query, cancellationToken);
            if (next.Equals(current))
            {
                return next;
            }

            current = next;
        }
    }

    private async Task<double> ValueAsync(string query, CancellationToken cancellationToken)
    {
        var result = await QueryAsync(query, cancellationToken);
        return result.GetArrayLength() == 0
            ? 0
            : double.Parse(result[0].GetProperty("value")[1].GetString()!, CultureInfo.InvariantCulture);
    }

    private async Task<int> SeriesAsync(string query, CancellationToken cancellationToken)
    {
        var deadline = DateTimeOffset.UtcNow + Patience;
        while (true)
        {
            var count = (await QueryAsync(query, cancellationToken)).GetArrayLength();
            if (count > 0 || DateTimeOffset.UtcNow > deadline)
            {
                return count;
            }

            await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
        }
    }

    private async Task<JsonElement> QueryAsync(string query, CancellationToken cancellationToken)
    {
        using var prometheus = new HttpClient { BaseAddress = _fixture.PrometheusAddress };
        using var response = await prometheus.GetAsync(new Uri($"/api/v1/query?query={Uri.EscapeDataString(query)}", UriKind.Relative), cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        var answer = JsonElement.Parse(body);
        answer.GetProperty("status").GetString().ShouldBe("success", query);
        return answer.GetProperty("data").GetProperty("result");
    }
}
