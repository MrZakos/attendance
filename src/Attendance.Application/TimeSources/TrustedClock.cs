using System.Globalization;
using Attendance.Domain.Time;
using Microsoft.Extensions.Logging;
using NodaTime;

namespace Attendance.Application.TimeSources;

public sealed partial class TrustedClock(
    TimeSourceChain chain,
    TimeSourceHealth health,
    TimeSourceMetrics metrics,
    TrustedClockOptions options,
    ILogger<TrustedClock> logger) : ITrustedClock
{
    private static readonly TimeSpan LocalAndUtcTolerance = TimeSpan.FromSeconds(1);
    private readonly ILogger<TrustedClock> _logger = logger;

    public async ValueTask<TrustedClockResult> NowAsync(string zoneId, CancellationToken cancellationToken)
    {
        var zone = DateTimeZoneProviders.Tzdb[zoneId];
        List<string>? attempts = null;
        TimeSpan? firstSkew = null;

        foreach (var source in health.Order(chain.Sources))
        {
            var result = await source.ReadAsync(zoneId, cancellationToken);
            switch (result)
            {
                case TimeSourceAnswered answered:
                    var reading = answered.Reading;
                    metrics.RecordDuration(reading.Provider, reading.RoundTrip);
                    var check = Check(reading, zoneId, zone);
                    if (check.Rejection is { } rejection)
                    {
                        health.RecordFailure(reading.Provider);
                        Unusable(ref attempts, reading.Provider, TimeSourceMetrics.Rejected, rejection);
                        break;
                    }

                    if (check.Skew.Duration() <= options.MaxServerSkew)
                    {
                        return Accept(reading, check.Skew);
                    }

                    if (firstSkew is { } earlierSkew && (check.Skew - earlierSkew).Duration() <= options.ProviderAgreement)
                    {
                        LogServerClockSkew(check.Skew.TotalSeconds);
                        return Accept(reading, check.Skew);
                    }

                    firstSkew ??= check.Skew;
                    Unusable(ref attempts, reading.Provider, TimeSourceMetrics.Skewed, Seconds(check.Skew, "from the server clock"));
                    break;

                case TimeSourceRateLimited limited:
                    health.Rest(limited.Provider, limited.RetryAfter);
                    Unusable(ref attempts, limited.Provider, TimeSourceMetrics.RateLimited, Seconds(limited.RetryAfter, "until retry"));
                    break;

                case TimeSourceTimedOut timedOut:
                    health.RecordFailure(timedOut.Provider);
                    Unusable(ref attempts, timedOut.Provider, TimeSourceMetrics.TimedOut, "no answer in time");
                    break;

                case TimeSourceFailed failed:
                    health.RecordFailure(failed.Provider);
                    Unusable(ref attempts, failed.Provider, TimeSourceMetrics.Failed, failed.Reason);
                    break;
            }
        }

        LogNoTrustedTime(zoneId);
        return new NoTrustedTime(attempts ?? []);
    }

    private static ReadingCheck Check(TimeReading reading, string zoneId, DateTimeZone zone)
    {
        if (!string.Equals(reading.ZoneId, zoneId, StringComparison.Ordinal))
        {
            return ReadingCheck.Reject("answered for another zone");
        }

        if (reading.CacheAge > TimeSpan.Zero)
        {
            return ReadingCheck.Reject("served from a cache");
        }

        if ((reading.LocalTime - reading.UtcTime).Duration() >= LocalAndUtcTolerance)
        {
            return ReadingCheck.Reject("local and UTC times disagree");
        }

        var expectedOffset = zone.GetUtcOffset(Instant.FromDateTimeOffset(reading.UtcTime)).ToTimeSpan();
        if (reading.LocalTime.Offset != expectedOffset)
        {
            return ReadingCheck.Reject("offset contradicts the IANA rules");
        }

        var requestMidpoint = reading.RequestSentAt + (reading.RoundTrip / 2);
        return ReadingCheck.Accept(reading.UtcTime - requestMidpoint);
    }

    private static string Seconds(TimeSpan span, string meaning) =>
        string.Create(CultureInfo.InvariantCulture, $"{span.TotalSeconds:F1} s {meaning}");

    private TrustedTime Accept(TimeReading reading, TimeSpan skew)
    {
        health.RecordSuccess(reading.Provider);
        metrics.RecordOutcome(reading.Provider, TimeSourceMetrics.Answered);
        metrics.RecordSkew(reading.Provider, skew);

        var moment = reading.UtcTime.ToOffset(reading.LocalTime.Offset);
        return new TrustedTime(ClockTime.External(moment, reading.Provider), reading, skew);
    }

    private void Unusable(ref List<string>? attempts, string provider, string outcome, string detail)
    {
        metrics.RecordOutcome(provider, outcome);
        LogUnusable(provider, outcome, detail);
        (attempts ??= []).Add(string.Create(CultureInfo.InvariantCulture, $"{provider}: {outcome} ({detail})"));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Time source {Provider} gave no usable time: {Outcome} ({Detail})")]
    private partial void LogUnusable(string provider, string outcome, string detail);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Two time sources agree that the server clock is {SkewSeconds} s off")]
    private partial void LogServerClockSkew(double skewSeconds);

    [LoggerMessage(Level = LogLevel.Error, Message = "No time source gave a usable time for {ZoneId}")]
    private partial void LogNoTrustedTime(string zoneId);

    private readonly record struct ReadingCheck(string? Rejection, TimeSpan Skew)
    {
        public static ReadingCheck Reject(string reason) => new(reason, TimeSpan.Zero);

        public static ReadingCheck Accept(TimeSpan skew) => new(null, skew);
    }
}
