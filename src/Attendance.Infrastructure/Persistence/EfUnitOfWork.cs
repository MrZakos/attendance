using System.Text.RegularExpressions;
using Attendance.Application.Persistence;
using Attendance.Infrastructure.Idempotency;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Attendance.Infrastructure.Persistence;

internal sealed partial class EfUnitOfWork(AttendanceDbContext context) : IUnitOfWork
{
    private const int DuplicateKeyInUniqueIndex = 2601;
    private const int DuplicateKeyInUniqueConstraint = 2627;

    public async Task<CommitResult> CommitAsync(CancellationToken cancellationToken)
    {
        var completion = StagedCompletion();
        CommitResult conflict;
        try
        {
            await context.SaveChangesAsync(cancellationToken);
            return new Committed();
        }
        catch (DbUpdateConcurrencyException)
        {
            conflict = new ConcurrencyConflict();
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqlException
        {
            Number: DuplicateKeyInUniqueIndex or DuplicateKeyInUniqueConstraint,
        } duplicate)
        {
            conflict = new UniqueConflict(ConstraintName().Match(duplicate.Message).Groups["name"].Value);
        }

        context.ChangeTracker.Clear();
        return completion is not null && await WasCompletedEarlierAsync(completion, cancellationToken)
            ? new Committed()
            : conflict;
    }

    private IdempotencyRecord? StagedCompletion() =>
        context.ChangeTracker.Entries<IdempotencyRecord>()
            .Where(entry => entry.State == EntityState.Modified)
            .Select(entry => entry.Entity)
            .SingleOrDefault();

    private Task<bool> WasCompletedEarlierAsync(IdempotencyRecord completion, CancellationToken cancellationToken) =>
        context.IdempotencyRecords.AnyAsync(
            record => record.UserId == completion.UserId
                && record.Key == completion.Key
                && record.ClaimToken == completion.ClaimToken
                && record.Status == IdempotencyStatus.Completed,
            cancellationToken);

    [GeneratedRegex("(?:index|constraint) '(?<name>[^']+)'", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ConstraintName();
}
