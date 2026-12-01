using Attendance.Application.Persistence;

namespace Attendance.Application.Tests;

internal sealed class FakeUnitOfWork : IUnitOfWork
{
    public Queue<CommitResult> Results { get; } = new();

    public int Commits { get; private set; }

    public Task<CommitResult> CommitAsync(CancellationToken cancellationToken)
    {
        Commits++;
        return Task.FromResult(Results.TryDequeue(out var result) ? result : new Committed());
    }
}
