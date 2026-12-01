using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Attendance.EndToEnd.Tests;

[Collection(SerialClocking.Name)]
public sealed class MetricsTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(90);
    private readonly AppHostFixture _fixture;

    public MetricsTests(AppHostFixture fixture)
    {
        _fixture = fixture;
        fixture.TimeSources.Reset();
    }

    [Fact]
    public async Task ClockActionsAndRequestsReachPrometheus()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var employee = await Clocking.NewEmployeeAsync(_fixture, "mira", cancellationToken);
        await Clocking.ClockNowAsync(employee, Clocking.In, HttpStatusCode.Created, cancellationToken);

        (await SeriesAsync("attendance_clock_actions_total{action=\"clock-in\",outcome=\"recorded\"}", cancellationToken)).ShouldBeGreaterThan(0);
        (await SeriesAsync("http_server_request_duration_seconds_count{job=\"gateway\"}", cancellationToken)).ShouldBeGreaterThan(0);
        (await SeriesAsync("attendance_time_source_duration_seconds_bucket{provider=\"time.now\",le=\"0.25\"}", cancellationToken)).ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task GrafanaShowsTheDashboardFromPrometheus()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var grafana = new HttpClient { BaseAddress = _fixture.GrafanaAddress };
        using var prometheus = new HttpClient { BaseAddress = _fixture.PrometheusAddress };

        using var search = await grafana.GetAsync(new Uri("/api/search?query=Attendance%20core%20metrics", UriKind.Relative), cancellationToken);
        using var health = await grafana.SendAsync(AsAdmin(HttpMethod.Get, "/api/datasources/uid/prometheus/health"), cancellationToken);

        search.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await search.Content.ReadFromJsonAsync<JsonElement>(cancellationToken)).EnumerateArray()
            .Select(found => found.GetProperty("title").GetString())
            .Contains("Attendance core metrics", StringComparer.Ordinal)
            .ShouldBeTrue();
        health.StatusCode.ShouldBe(HttpStatusCode.OK, await health.Content.ReadAsStringAsync(cancellationToken));
        (await health.Content.ReadFromJsonAsync<JsonElement>(cancellationToken)).GetProperty("status").GetString().ShouldBe("OK");
        var dashboard = JsonNode.Parse(await File.ReadAllTextAsync(RepositoryFiles.PathOf("src", "Attendance.AppHost", "observability", "grafana", "dashboards", "attendance.json"), cancellationToken))!;
        foreach (var target in dashboard["panels"]!.AsArray().SelectMany(panel => panel!["targets"]!.AsArray()))
        {
            var query = (string)target!["expr"]!;
            using var answer = await prometheus.GetAsync(new Uri($"/api/v1/query?query={Uri.EscapeDataString(query)}", UriKind.Relative), cancellationToken);
            answer.StatusCode.ShouldBe(HttpStatusCode.OK, query);
            (await answer.Content.ReadFromJsonAsync<JsonElement>(cancellationToken)).GetProperty("status").GetString().ShouldBe("success", query);
        }
    }

    private HttpRequestMessage AsAdmin(HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes($"admin:{_fixture.GrafanaAdminPassword}")));
        return request;
    }

    private async Task<int> SeriesAsync(string selector, CancellationToken cancellationToken)
    {
        using var prometheus = new HttpClient { BaseAddress = _fixture.PrometheusAddress };
        var deadline = DateTimeOffset.UtcNow + Patience;
        while (true)
        {
            using var response = await prometheus.GetAsync(new Uri($"/api/v1/query?query={Uri.EscapeDataString(selector)}", UriKind.Relative), cancellationToken);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(cancellationToken));
            var count = (await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken)).GetProperty("data").GetProperty("result").GetArrayLength();
            if (count > 0 || DateTimeOffset.UtcNow > deadline)
            {
                return count;
            }

            await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
        }
    }
}
