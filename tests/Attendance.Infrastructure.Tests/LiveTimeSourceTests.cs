using Attendance.Application.TimeSources;
using Attendance.Infrastructure.TimeSources;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using static Attendance.Infrastructure.Tests.TimeSourceFixtures;

namespace Attendance.Infrastructure.Tests;

public sealed class LiveTimeSourceTests
{
    public static bool Enabled =>
        string.Equals(Environment.GetEnvironmentVariable("ATTENDANCE_LIVE_TESTS"), "1", StringComparison.Ordinal);

    [Theory(SkipUnless = nameof(Enabled), Skip = "Calls the real provider; set ATTENDANCE_LIVE_TESTS=1 to run it.")]
    [InlineData(TimeNowSource.ProviderName)]
    [InlineData(TimeFooSource.ProviderName)]
    public async Task ProviderGivesATrustedZurichTime(string provider)
    {
        using var services = TimeSourceServices.Build(handler: null);
        using var meterFactory = new TestMeterFactory();
        var options = new TrustedClockOptions();
        var source = services.GetRequiredService<TimeSourceChain>().Sources
            .Single(candidate => string.Equals(candidate.Name, provider, StringComparison.Ordinal));
        var clock = new TrustedClock(
            new TimeSourceChain([source]),
            new TimeSourceHealth(TimeProvider.System, options),
            new TimeSourceMetrics(meterFactory),
            options,
            NullLogger<TrustedClock>.Instance);

        var result = await clock.NowAsync(Zurich, TestContext.Current.CancellationToken);

        var trusted = result.ShouldBeOfType<TrustedTime>();
        trusted.Time.Origin.ShouldBe(provider);
        trusted.ServerSkew.Duration().ShouldBeLessThan(options.MaxServerSkew);
    }
}
