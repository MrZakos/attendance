namespace Attendance.Application.TimeSources;

public interface ITimeSource
{
    string Name { get; }

    ValueTask<TimeSourceResult> ReadAsync(string zoneId, CancellationToken cancellationToken);
}
