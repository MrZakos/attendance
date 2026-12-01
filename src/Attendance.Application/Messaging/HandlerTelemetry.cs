using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Attendance.Application.Messaging;

public sealed class HandlerTelemetry
{
    public const string SourceName = "Attendance.Application";
    private const string NoResult = "none";
    private const string Failed = "exception";
    private static readonly ActivitySource Source = new(SourceName);
    private readonly Histogram<double> _duration;
    private readonly TimeProvider _clock;

    public HandlerTelemetry(IMeterFactory meterFactory, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(meterFactory);

        _clock = clock;
        _duration = meterFactory.Create(SourceName)
            .CreateHistogram<double>("attendance.handler.duration", "s", "Time a command or query handler took");
    }

    public async Task<TResult> MeasureAsync<TResult>(string handler, Func<Task<TResult>> run)
    {
        ArgumentNullException.ThrowIfNull(run);

        using var activity = Source.StartActivity(handler);
        var started = _clock.GetTimestamp();
        var outcome = Failed;
        try
        {
            var result = await run();
            outcome = result?.GetType().Name ?? NoResult;
            return result;
        }
        finally
        {
            activity?.SetTag("outcome", outcome);
            _duration.Record(
                _clock.GetElapsedTime(started).TotalSeconds,
                new KeyValuePair<string, object?>("handler", handler),
                new KeyValuePair<string, object?>("outcome", outcome));
        }
    }
}
