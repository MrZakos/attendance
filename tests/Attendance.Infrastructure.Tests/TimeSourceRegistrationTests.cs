using System.Net;
using Attendance.Application.TimeSources;
using Attendance.Infrastructure.TimeSources;
using Microsoft.Extensions.DependencyInjection;
using static Attendance.Infrastructure.Tests.TimeSourceFixtures;

namespace Attendance.Infrastructure.Tests;

public sealed class TimeSourceRegistrationTests
{
    [Fact]
    public void ChainAsksTimeNowFirstThenTimeFoo()
    {
        using var services = TimeSourceServices.Build(StubHttpHandler.Json("{}"));

        services.GetRequiredService<TimeSourceChain>().Sources.Select(source => source.Name)
            .ShouldBe([TimeNowSource.ProviderName, TimeFooSource.ProviderName]);
        services.GetRequiredService<ITrustedClock>().ShouldBeOfType<TrustedClock>();
    }

    [Fact]
    public async Task TimeSourceCallsAreNeverRetriedByTheDefaultResilienceHandler()
    {
        var handler = new StubHttpHandler(HttpStatusCode.ServiceUnavailable, "unavailable");
        using var services = TimeSourceServices.Build(
            handler,
            before: collection => collection.ConfigureHttpClientDefaults(http => http.AddStandardResilienceHandler()));

        var result = await services.GetRequiredService<TimeNowSource>().ReadAsync(Zurich, TestContext.Current.CancellationToken);

        result.ShouldBeOfType<TimeSourceFailed>().Reason.ShouldBe("HTTP 503");
        handler.Calls.ShouldBe(1);
    }
}
