using System.Collections.Concurrent;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Attendance.Gateway.Tests;

public sealed class StubApi : IAsyncDisposable
{
    private readonly WebApplication _app;

    private StubApi(WebApplication app) => _app = app;

    public Uri Address => new(_app.Urls.First());

    public ConcurrentQueue<string> Paths { get; } = new();

    public TaskCompletionSource Gate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public static async Task<StubApi> StartAsync(CancellationToken cancellationToken)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        var app = builder.Build();
        var stub = new StubApi(app);
        app.Run(stub.AnswerAsync);
        await app.StartAsync(cancellationToken);
        return stub;
    }

    public static TimeSpan ImportDelay { get; } = TimeSpan.FromSeconds(2);

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    private async Task AnswerAsync(HttpContext context)
    {
        Paths.Enqueue(context.Request.Path);
        if (context.Request.Path.StartsWithSegments("/slow", StringComparison.Ordinal) || context.Request.Path.StartsWithSegments("/assets/slow", StringComparison.Ordinal))
        {
            await Gate.Task.WaitAsync(context.RequestAborted);
        }

        if (context.Request.Path.Value?.EndsWith("/employees/import", StringComparison.Ordinal) == true)
        {
            await Task.Delay(ImportDelay, context.RequestAborted);
        }

        await context.Response.WriteAsJsonAsync(
            new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                ["path"] = context.Request.Path,
                ["forwardedFor"] = context.Request.Headers["X-Forwarded-For"].ToString(),
                ["forwardedProto"] = context.Request.Headers["X-Forwarded-Proto"].ToString(),
            },
            context.RequestAborted);
    }
}
