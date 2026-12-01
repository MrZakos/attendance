using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Attendance.Application.TimeSources;

public sealed class TimeSourceMetrics
{
    public const string MeterName = "Attendance.TimeSources";
    public const string RequestsInstrument = "attendance.time_source.requests";
    public const string DurationInstrument = "attendance.time_source.duration";
    public const string SkewInstrument = "attendance.time_source.skew";

    public const string Answered = "answered";
    public const string Failed = "failed";
    public const string TimedOut = "timed_out";
    public const string RateLimited = "rate_limited";
    public const string Rejected = "rejected";
    public const string Skewed = "skewed";

    private const string ProviderTag = "provider";
    private const string OutcomeTag = "outcome";

    private readonly Counter<long> _requests;
    private readonly Histogram<double> _duration;
    private readonly Histogram<double> _skew;

    public TimeSourceMetrics(IMeterFactory meterFactory)
    {
        ArgumentNullException.ThrowIfNull(meterFactory);

        var meter = meterFactory.Create(new MeterOptions(MeterName));
        _requests = meter.CreateCounter<long>(RequestsInstrument, "{request}", "Time-source requests by provider and outcome");
        _duration = meter.CreateHistogram(
            DurationInstrument,
            "s",
            "Round trip of each time-source request",
            tags: null,
            advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = [0.025, 0.05, 0.1, 0.25, 0.5, 0.75, 1, 1.5, 2.5, 5] });
        _skew = meter.CreateHistogram(
            SkewInstrument,
            "s",
            "Provider time minus server time at the request midpoint",
            tags: null,
            advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = [-120, -10, -2, -1, -0.5, -0.1, 0, 0.1, 0.5, 1, 2, 10, 120] });
    }

    public void RecordOutcome(string provider, string outcome) =>
        _requests.Add(1, new TagList { { ProviderTag, provider }, { OutcomeTag, outcome } });

    public void RecordDuration(string provider, TimeSpan roundTrip) =>
        _duration.Record(roundTrip.TotalSeconds, new TagList { { ProviderTag, provider } });

    public void RecordSkew(string provider, TimeSpan skew) =>
        _skew.Record(skew.TotalSeconds, new TagList { { ProviderTag, provider } });
}
