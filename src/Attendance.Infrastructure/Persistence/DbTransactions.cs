using Microsoft.EntityFrameworkCore;

namespace Attendance.Infrastructure.Persistence;

internal static class DbTransactions
{
    public static Task InTransactionAsync(this DbContext context, Func<CancellationToken, Task> work, CancellationToken cancellationToken) =>
        context.Database.CreateExecutionStrategy().ExecuteAsync(
            async token =>
            {
                context.ChangeTracker.Clear();
                await using var transaction = await context.Database.BeginTransactionAsync(token);
                await work(token);
                await transaction.CommitAsync(CancellationToken.None);
            },
            cancellationToken);

    public static Task<bool> InTransactionAsync(this DbContext context, Func<CancellationToken, Task<bool>> work, CancellationToken cancellationToken) =>
        context.Database.CreateExecutionStrategy().ExecuteAsync(
            async token =>
            {
                context.ChangeTracker.Clear();
                await using var transaction = await context.Database.BeginTransactionAsync(token);
                if (!await work(token))
                {
                    await transaction.RollbackAsync(token);
                    return false;
                }

                await transaction.CommitAsync(CancellationToken.None);
                return true;
            },
            cancellationToken);
}
