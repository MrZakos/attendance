using Attendance.Application.TimeSources;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using static Attendance.Application.Tests.Readings;

namespace Attendance.Application.Tests;

public sealed class TrustedClockTests : IDisposable
{
    private readonly TestMeterFactory _meterFactory = new();
    private readonly FakeTimeProvider _time = new(ServerStart);
    private readonly TrustedClockOptions _options = new();

    public void Dispose() => _meterFactory.Dispose();

    [Fact]
    public async Task PrimaryAnswerIsAcceptedWithItsZurichOffset()
    {
        var primary = new ScriptedTimeSource(Primary, Answer(Primary, Winter));
        var fallback = new ScriptedTimeSource(Fallback, Answer(Fallback, Winter));

        var result = await Clock(primary, fallback).NowAsync(Zurich, TestContext.Current.CancellationToken);

        var trusted = result.ShouldBeOfType<TrustedTime>();
        trusted.Time.Moment.ShouldBe(At(Winter));
        trusted.Time.Moment.Offset.ShouldBe(TimeSpan.FromHours(1));
        trusted.Time.Origin.ShouldBe(Primary);
        fallback.Calls.ShouldBe(0);
    }

    [Theory]
    [InlineData(PrimaryFailure.HttpError)]
    [InlineData(PrimaryFailure.TimedOut)]
    [InlineData(PrimaryFailure.RateLimited)]
    [InlineData(PrimaryFailure.OffsetAgainstTheIanaRules)]
    [InlineData(PrimaryFailure.LocalAndUtcDisagree)]
    [InlineData(PrimaryFailure.ServedFromACache)]
    [InlineData(PrimaryFailure.AnsweredForAnotherZone)]
    public async Task UnusablePrimaryHandsOverToTheFallback(PrimaryFailure failure)
    {
        var primary = new ScriptedTimeSource(Primary, PrimaryResult(failure));
        var fallback = new ScriptedTimeSource(Fallback, Answer(Fallback, Winter));

        var result = await Clock(primary, fallback).NowAsync(Zurich, TestContext.Current.CancellationToken);

        result.ShouldBeOfType<TrustedTime>().Time.Origin.ShouldBe(Fallback);
    }

    [Theory]
    [InlineData("2026-10-25T02:30:00+02:00")]
    [InlineData("2026-10-25T02:30:00+01:00")]
    [InlineData("2026-03-29T03:00:00+02:00")]
    [InlineData("2027-10-31T02:30:00+01:00")]
    [InlineData("2027-03-28T01:59:59+01:00")]
    public async Task ReadingsAtADaylightSavingChangeAreAccepted(string local)
    {
        var primary = new ScriptedTimeSource(Primary, Answer(Primary, local));

        var result = await Clock(primary).NowAsync(Zurich, TestContext.Current.CancellationToken);

        var trusted = result.ShouldBeOfType<TrustedTime>();
        trusted.Time.Moment.ShouldBe(At(local));
        trusted.Time.Moment.Offset.ShouldBe(At(local).Offset);
    }

    [Theory]
    [InlineData("2026-03-29T02:30:00+01:00")]
    [InlineData("2026-03-29T02:30:00+02:00")]
    [InlineData("2026-07-15T10:00:00+01:00")]
    public async Task ReadingsWhoseOffsetZurichDoesNotUseAreRejected(string local)
    {
        var primary = new ScriptedTimeSource(Primary, Answer(Primary, local));

        var result = await Clock(primary).NowAsync(Zurich, TestContext.Current.CancellationToken);

        result.ShouldBeOfType<NoTrustedTime>();
    }

    [Fact]
    public async Task SkewWithinTwoMinutesIsAccepted()
    {
        var primary = new ScriptedTimeSource(Primary, Answer(Primary, Winter, serverSkew: TimeSpan.FromSeconds(90)));

        var result = await Clock(primary).NowAsync(Zurich, TestContext.Current.CancellationToken);

        result.ShouldBeOfType<TrustedTime>().ServerSkew.ShouldBe(TimeSpan.FromSeconds(90));
    }

    [Fact]
    public async Task SingleReadingFarFromTheServerClockIsRefused()
    {
        var primary = new ScriptedTimeSource(Primary, Answer(Primary, Winter, serverSkew: TimeSpan.FromMinutes(3)));

        var result = await Clock(primary).NowAsync(Zurich, TestContext.Current.CancellationToken);

        result.ShouldBeOfType<NoTrustedTime>();
    }

    [Fact]
    public async Task TwoAgreeingProvidersOutvoteADriftingServerClock()
    {
        var primary = new ScriptedTimeSource(Primary, Answer(Primary, Winter, serverSkew: TimeSpan.FromMinutes(3)));
        var fallback = new ScriptedTimeSource(Fallback, Answer(Fallback, Winter, serverSkew: TimeSpan.FromMinutes(3) + TimeSpan.FromSeconds(2)));

        var result = await Clock(primary, fallback).NowAsync(Zurich, TestContext.Current.CancellationToken);

        var trusted = result.ShouldBeOfType<TrustedTime>();
        trusted.Time.Origin.ShouldBe(Fallback);
        trusted.ServerSkew.ShouldBe(TimeSpan.FromMinutes(3) + TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task TwoDisagreeingSkewedProvidersAreRefused()
    {
        var primary = new ScriptedTimeSource(Primary, Answer(Primary, Winter, serverSkew: TimeSpan.FromMinutes(3)));
        var fallback = new ScriptedTimeSource(Fallback, Answer(Fallback, Winter, serverSkew: TimeSpan.FromMinutes(10)));

        var result = await Clock(primary, fallback).NowAsync(Zurich, TestContext.Current.CancellationToken);

        result.ShouldBeOfType<NoTrustedTime>().Attempts.Count.ShouldBe(2);
    }

    [Fact]
    public async Task ProviderRestsAfterThreeFailuresAndReturnsAfterTheRestPeriod()
    {
        var primary = new ScriptedTimeSource(Primary, new TimeSourceFailed(Primary, "HTTP 502"));
        var fallback = new ScriptedTimeSource(Fallback, Answer(Fallback, Winter));
        var clock = Clock(primary, fallback);

        for (var call = 0; call < 3; call++)
        {
            await clock.NowAsync(Zurich, TestContext.Current.CancellationToken);
        }

        await clock.NowAsync(Zurich, TestContext.Current.CancellationToken);
        primary.Calls.ShouldBe(3);

        _time.Advance(_options.RestPeriod + TimeSpan.FromSeconds(1));
        await clock.NowAsync(Zurich, TestContext.Current.CancellationToken);
        primary.Calls.ShouldBe(4);
    }

    [Fact]
    public async Task RateLimitedProviderRestsForItsRetryAfter()
    {
        var primary = new ScriptedTimeSource(Primary, new TimeSourceRateLimited(Primary, TimeSpan.FromSeconds(90)), Answer(Primary, Winter));
        var fallback = new ScriptedTimeSource(Fallback, Answer(Fallback, Winter));
        var clock = Clock(primary, fallback);

        await clock.NowAsync(Zurich, TestContext.Current.CancellationToken);
        _time.Advance(TimeSpan.FromSeconds(60));
        (await clock.NowAsync(Zurich, TestContext.Current.CancellationToken)).ShouldBeOfType<TrustedTime>().Time.Origin.ShouldBe(Fallback);
        primary.Calls.ShouldBe(1);

        _time.Advance(TimeSpan.FromSeconds(31));
        (await clock.NowAsync(Zurich, TestContext.Current.CancellationToken)).ShouldBeOfType<TrustedTime>().Time.Origin.ShouldBe(Primary);
    }

    [Fact]
    public async Task RestingProvidersAreStillAskedWhenEveryProviderRests()
    {
        var primary = new ScriptedTimeSource(Primary, new TimeSourceFailed(Primary, "HTTP 502"));
        var fallback = new ScriptedTimeSource(Fallback, new TimeSourceTimedOut(Fallback));
        var clock = Clock(primary, fallback);

        for (var call = 0; call < 3; call++)
        {
            await clock.NowAsync(Zurich, TestContext.Current.CancellationToken);
        }

        var result = await clock.NowAsync(Zurich, TestContext.Current.CancellationToken);

        result.ShouldBeOfType<NoTrustedTime>().Attempts.ShouldBe(
        [
            "time.now: failed (HTTP 502)",
            "time.foo: timed_out (no answer in time)",
        ]);
        primary.Calls.ShouldBe(4);
        fallback.Calls.ShouldBe(4);
    }

    [Fact]
    public async Task CallerCancellationIsRethrownAndNotHeldAgainstTheProvider()
    {
        var primary = new ScriptedTimeSource(Primary, Answer(Primary, Winter));
        var fallback = new ScriptedTimeSource(Fallback, Answer(Fallback, Winter));
        var clock = Clock(primary, fallback);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        for (var call = 0; call < 3; call++)
        {
            await Should.ThrowAsync<OperationCanceledException>(clock.NowAsync(Zurich, cancelled.Token).AsTask());
        }

        var result = await clock.NowAsync(Zurich, TestContext.Current.CancellationToken);
        result.ShouldBeOfType<TrustedTime>().Time.Origin.ShouldBe(Primary);
    }

    [Fact]
    public async Task EachProviderOutcomeIsCounted()
    {
        using var requests = new MetricCollector<long>(_meterFactory, TimeSourceMetrics.MeterName, TimeSourceMetrics.RequestsInstrument);
        var primary = new ScriptedTimeSource(Primary, new TimeSourceFailed(Primary, "HTTP 502"));
        var fallback = new ScriptedTimeSource(Fallback, Answer(Fallback, Winter));

        await Clock(primary, fallback).NowAsync(Zurich, TestContext.Current.CancellationToken);

        var outcomes = requests.GetMeasurementSnapshot()
            .Select(measurement => $"{measurement.Tags["provider"]}:{measurement.Tags["outcome"]}")
            .ToArray();
        outcomes.ShouldBe(["time.now:failed", "time.foo:answered"]);
    }

    private static TimeSourceResult PrimaryResult(PrimaryFailure failure) => failure switch
    {
        PrimaryFailure.HttpError => new TimeSourceFailed(Primary, "HTTP 502"),
        PrimaryFailure.TimedOut => new TimeSourceTimedOut(Primary),
        PrimaryFailure.RateLimited => new TimeSourceRateLimited(Primary, TimeSpan.FromSeconds(90)),
        PrimaryFailure.OffsetAgainstTheIanaRules => Answer(Primary, "2026-11-30T18:48:42+02:00"),
        PrimaryFailure.LocalAndUtcDisagree => Answer(Primary, Winter, utc: "2026-11-30T16:50:00Z"),
        PrimaryFailure.ServedFromACache => Answer(Primary, Winter, cacheAge: TimeSpan.FromSeconds(5)),
        PrimaryFailure.AnsweredForAnotherZone => Answer(Primary, Winter, zone: "Europe/Berlin"),
        _ => throw new ArgumentOutOfRangeException(nameof(failure), failure, null),
    };

    private TrustedClock Clock(params ITimeSource[] sources) =>
        new(
            new TimeSourceChain(sources),
            new TimeSourceHealth(_time, _options),
            new TimeSourceMetrics(_meterFactory),
            _options,
            NullLogger<TrustedClock>.Instance);
}
