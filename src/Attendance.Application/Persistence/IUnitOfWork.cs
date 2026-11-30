namespace Attendance.Application.Persistence;

public interface IUnitOfWork
{
    Task<CommitResult> CommitAsync(CancellationToken cancellationToken);
}
