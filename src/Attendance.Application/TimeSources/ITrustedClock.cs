namespace Attendance.Application.TimeSources;

public interface ITrustedClock
{
    ValueTask<TrustedClockResult> NowAsync(string zoneId, CancellationToken cancellationToken);
}
