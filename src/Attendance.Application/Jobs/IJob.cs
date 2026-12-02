namespace Attendance.Application.Jobs;

public interface IJob
{
    string Name { get; }

    TimeSpan Interval { get; }

    TimeSpan LockTime { get; }

    Task RunAsync(CancellationToken cancellationToken);
}
