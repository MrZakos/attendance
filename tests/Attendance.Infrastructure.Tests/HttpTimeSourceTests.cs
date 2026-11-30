using System.Globalization;
using System.Net;
using Attendance.Application.TimeSources;
using Attendance.Infrastructure.TimeSources;
using Microsoft.Extensions.DependencyInjection;
using static Attendance.Infrastructure.Tests.TimeSourceFixtures;

namespace Attendance.Infrastructure.Tests;

public sealed class HttpTimeSourceTests
{
    [Theory]
    [InlineData(TimeNowWinter, "2026-11-30T17:48:42.850304+01:00", "2026-11-30T16:48:42.850304Z")]
    [InlineData(TimeNowSummer, "2026-07-15T10:00:00.123456+02:00", "2026-07-15T08:00:00.123456Z")]
    public async Task TimeNowBodyBecomesAReading(string body, string local, string utc)
    {
        var handler = StubHttpHandler.Json(body);
        using var services = TimeSourceServices.Build(handler);

        var result = await services.GetRequiredService<TimeNowSource>().ReadAsync(Zurich, TestContext.Current.CancellationToken);

        var reading = result.ShouldBeOfType<TimeSourceAnswered>().Reading;
        reading.Provider.ShouldBe(TimeNowSource.ProviderName);
        reading.ZoneId.ShouldBe(Zurich);
        reading.LocalTime.ShouldBe(At(local));
        reading.LocalTime.Offset.ShouldBe(At(local).Offset);
        reading.UtcTime.ShouldBe(At(utc));
        reading.CacheAge.ShouldBeNull();
        reading.RawResponse.ShouldBe(body);
        handler.LastRequestUri.ShouldBe(new Uri("https://time.now/developer/api/timezone/Europe/Zurich"));
        handler.LastRequestAskedForNoCache.ShouldBeTrue();
    }

    [Theory]
    [InlineData(TimeFooWinter, "2026-11-30T19:45:18+01:00", "2026-11-30T18:45:18.588Z")]
    [InlineData(TimeFooSummer, "2026-07-15T10:00:00+02:00", "2026-07-15T08:00:00.123Z")]
    public async Task TimeFooBodyBecomesAReading(string body, string local, string utc)
    {
        var handler = StubHttpHandler.Json(body);
        using var services = TimeSourceServices.Build(handler);

        var result = await services.GetRequiredService<TimeFooSource>().ReadAsync(Zurich, TestContext.Current.CancellationToken);

        var reading = result.ShouldBeOfType<TimeSourceAnswered>().Reading;
        reading.Provider.ShouldBe(TimeFooSource.ProviderName);
        reading.LocalTime.ShouldBe(At(local));
        reading.LocalTime.Offset.ShouldBe(At(local).Offset);
        reading.UtcTime.ShouldBe(At(utc));
        handler.LastRequestUri.ShouldBe(new Uri("https://time.foo/api/v1/now?format=iso&tz=Europe/Zurich"));
        handler.LastRequestAskedForNoCache.ShouldBeTrue();
    }

    [Fact]
    public async Task TimeFooAnswerThatIsNotOkIsAFailure()
    {
        using var services = TimeSourceServices.Build(StubHttpHandler.Json(TimeFooNotOk));

        var result = await services.GetRequiredService<TimeFooSource>().ReadAsync(Zurich, TestContext.Current.CancellationToken);

        result.ShouldBeOfType<TimeSourceFailed>().Reason.ShouldBe("unexpected response");
    }

    [Fact]
    public async Task MalformedBodyIsAFailure()
    {
        using var services = TimeSourceServices.Build(StubHttpHandler.Json(Truncated));

        var result = await services.GetRequiredService<TimeNowSource>().ReadAsync(Zurich, TestContext.Current.CancellationToken);

        result.ShouldBeOfType<TimeSourceFailed>().Reason.ShouldBe("malformed response");
    }

    [Fact]
    public async Task ServerErrorIsAFailure()
    {
        using var services = TimeSourceServices.Build(new StubHttpHandler(HttpStatusCode.BadGateway, "bad gateway"));

        var result = await services.GetRequiredService<TimeNowSource>().ReadAsync(Zurich, TestContext.Current.CancellationToken);

        result.ShouldBeOfType<TimeSourceFailed>().Reason.ShouldBe("HTTP 502");
    }

    [Fact]
    public async Task TooManyRequestsCarriesTheRetryAfter()
    {
        var handler = new StubHttpHandler(
            HttpStatusCode.TooManyRequests,
            "{}",
            response => response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(90)));
        using var services = TimeSourceServices.Build(handler);

        var result = await services.GetRequiredService<TimeFooSource>().ReadAsync(Zurich, TestContext.Current.CancellationToken);

        result.ShouldBeOfType<TimeSourceRateLimited>().RetryAfter.ShouldBe(TimeSpan.FromSeconds(90));
    }

    [Fact]
    public async Task CacheAgeIsReportedForTheClockToReject()
    {
        var handler = new StubHttpHandler(HttpStatusCode.OK, TimeNowWinter, response => response.Headers.Age = TimeSpan.FromSeconds(30));
        using var services = TimeSourceServices.Build(handler);

        var result = await services.GetRequiredService<TimeNowSource>().ReadAsync(Zurich, TestContext.Current.CancellationToken);

        result.ShouldBeOfType<TimeSourceAnswered>().Reading.CacheAge.ShouldBe(TimeSpan.FromSeconds(30));
    }

    [Fact]
    public async Task SlowAnswerTimesOut()
    {
        using var services = TimeSourceServices.Build(new HangingHttpHandler(), requestTimeout: "00:00:00.2");

        var result = await services.GetRequiredService<TimeNowSource>().ReadAsync(Zurich, TestContext.Current.CancellationToken);

        result.ShouldBeOfType<TimeSourceTimedOut>();
    }

    [Fact]
    public async Task CallerCancellationIsRethrown()
    {
        using var services = TimeSourceServices.Build(new HangingHttpHandler(), requestTimeout: "00:00:05");
        using var caller = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await Should.ThrowAsync<OperationCanceledException>(
            services.GetRequiredService<TimeNowSource>().ReadAsync(Zurich, caller.Token).AsTask());
    }

    private static DateTimeOffset At(string isoWithOffset) =>
        DateTimeOffset.Parse(isoWithOffset, CultureInfo.InvariantCulture, DateTimeStyles.None);
}
