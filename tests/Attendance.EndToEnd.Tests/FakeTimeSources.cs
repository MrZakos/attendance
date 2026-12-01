using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using NodaTime;

namespace Attendance.EndToEnd.Tests;

public sealed class FakeTimeSources : IAsyncDisposable
{
    public const string TimeNow = "time.now";
    public const string TimeFoo = "time.foo";
    private static readonly DateTimeZone Zurich = DateTimeZoneProviders.Tzdb["Europe/Zurich"];
    private readonly ConcurrentDictionary<string, ProviderScript> _scripts = new(StringComparer.Ordinal);
    private readonly WebApplication _app;

    private FakeTimeSources(WebApplication app) => _app = app;

    public Uri TimeNowBaseAddress => new(BaseAddress, "now/");

    public Uri TimeFooBaseAddress => new(BaseAddress, "foo/");

    private Uri BaseAddress => new(_app.Urls.First().TrimEnd('/') + "/");

    public static async Task<FakeTimeSources> StartAsync(CancellationToken cancellationToken)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        var app = builder.Build();
        var sources = new FakeTimeSources(app);
        app.MapGet("/now/developer/api/timezone/{**zone}", (string zone, HttpContext context) => sources.AnswerAsync(TimeNow, zone, context));
        app.MapGet("/foo/api/v1/now", (string tz, HttpContext context) => sources.AnswerAsync(TimeFoo, tz, context));
        await app.StartAsync(cancellationToken);
        return sources;
    }

    public static DateTimeOffset ZurichNow() => SystemClock.Instance.GetCurrentInstant().InZone(Zurich).ToDateTimeOffset();

    public void Answer(DateTimeOffset local)
    {
        _scripts[TimeNow] = new ProviderScript(local, null, null);
        _scripts[TimeFoo] = new ProviderScript(local, null, null);
    }

    public void Script(string provider, DateTimeOffset? local = null, TimeSpan? delay = null, int? status = null) =>
        _scripts[provider] = new ProviderScript(local, delay, status);

    public void Reset() => _scripts.Clear();

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    private static string Iso(DateTimeOffset value) => value.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffffzzz", CultureInfo.InvariantCulture);

    private async Task AnswerAsync(string provider, string zone, HttpContext context)
    {
        var script = _scripts.GetValueOrDefault(provider);
        if (script?.Delay is { } delay)
        {
            await Task.Delay(delay, context.RequestAborted);
        }

        if (script?.Status is { } status)
        {
            context.Response.StatusCode = status;
            return;
        }

        var local = script?.Local ?? ZurichNow();
        var body = string.Equals(provider, TimeNow, StringComparison.Ordinal)
            ? new JsonObject { ["datetime"] = Iso(local), ["utc_datetime"] = Iso(local.ToUniversalTime()), ["timezone"] = zone }
            : new JsonObject { ["ok"] = true, ["utc"] = Iso(local.ToUniversalTime()), ["tz"] = zone, ["value"] = Iso(local) };
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsync(body.ToJsonString(), context.RequestAborted);
    }

    private sealed record ProviderScript(DateTimeOffset? Local, TimeSpan? Delay, int? Status);
}
