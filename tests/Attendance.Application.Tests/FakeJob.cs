using Attendance.Application.Jobs;

namespace Attendance.Application.Tests;

internal sealed class FakeJob(Func<CancellationToken, Task> work) : IJob
{
    public string Name => "fake-job";

    public TimeSpan Interval => TimeSpan.FromMinutes(5);

    public TimeSpan LockTime => TimeSpan.FromMinutes(4);

    public Task RunAsync(CancellationToken cancellationToken) => work(cancellationToken);
}
