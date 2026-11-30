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
        _duration = meter.CreateHistogram<double>(DurationInstrument, "s", "Round trip of each time-source request");
        _skew = meter.CreateHistogram<double>(SkewInstrument, "s", "Provider time minus server time at the request midpoint");
    }

    public void RecordOutcome(string provider, string outcome) =>
        _requests.Add(1, new TagList { { ProviderTag, provider }, { OutcomeTag, outcome } });

    public void RecordDuration(string provider, TimeSpan roundTrip) =>
        _duration.Record(roundTrip.TotalSeconds, new TagList { { ProviderTag, provider } });

    public void RecordSkew(string provider, TimeSpan skew) =>
        _skew.Record(skew.TotalSeconds, new TagList { { ProviderTag, provider } });
}
