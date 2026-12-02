using Attendance.Domain.Identity;
using Microsoft.Extensions.Logging;

namespace Attendance.Infrastructure.Jobs;

internal sealed partial class CompanyCursor(ILogger logger)
{
    private readonly ILogger _logger = logger;
    private int _next;

    public async Task ForEachAsync(IReadOnlyList<TenantId> companies, Func<TenantId, CancellationToken, Task> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(companies);
        ArgumentNullException.ThrowIfNull(work);

        if (companies.Count == 0)
        {
            return;
        }

        var start = Volatile.Read(ref _next) % companies.Count;
        var failed = 0;
        for (var offset = 0; offset < companies.Count; offset++)
        {
            var index = (start + offset) % companies.Count;
            try
            {
                await work(companies[index], cancellationToken);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                failed++;
                LogCompanyFailed(companies[index].Value, exception);
            }

            Volatile.Write(ref _next, index + 1);
        }

        if (failed > 0)
        {
            throw new InvalidOperationException($"The job failed for {failed} of {companies.Count} companies.");
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "A job failed for company {Company}; the others went on")]
    private partial void LogCompanyFailed(Guid company, Exception exception);
}
