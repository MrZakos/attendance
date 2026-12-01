using Attendance.Application.TimeSources;
using Attendance.Domain.Time;

namespace Attendance.Application.Tests;

internal sealed class FakeTrustedClock : ITrustedClock
{
    public DateTimeOffset? Now { get; set; }

    public int Calls { get; private set; }

    public Exception? Failure { get; set; }

    public ValueTask<TrustedClockResult> NowAsync(string zoneId, CancellationToken cancellationToken)
    {
        Calls++;
        if (Failure is not null)
        {
            throw Failure;
        }

        if (Now is not { } now)
        {
            return ValueTask.FromResult<TrustedClockResult>(new NoTrustedTime(["time.now: timed out", "time.foo: failed"]));
        }

        var reading = new TimeReading("time.now", zoneId, now, now.ToUniversalTime(), now, TimeSpan.FromMilliseconds(120), null, "{}");
        return ValueTask.FromResult<TrustedClockResult>(new TrustedTime(ClockTime.External(now, "time.now"), reading, TimeSpan.FromMilliseconds(-40)));
    }
}
