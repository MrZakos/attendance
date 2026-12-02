using Attendance.Domain.Identity;
using Microsoft.Extensions.Logging;

namespace Attendance.Infrastructure.Jobs;

internal static partial class CompanyRuns
{
    public static async Task ForEachAsync(
        IReadOnlyList<TenantId> companies,
        int run,
        Func<TenantId, CancellationToken, Task> work,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(companies);
        ArgumentNullException.ThrowIfNull(work);

        var failed = 0;
        for (var offset = 0; offset < companies.Count; offset++)
        {
            var company = companies[(int)(((uint)run + (uint)offset) % (uint)companies.Count)];
            try
            {
                await work(company, cancellationToken);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                failed++;
                LogCompanyFailed(logger, company.Value, exception);
            }
        }

        if (failed > 0)
        {
            throw new InvalidOperationException($"The job failed for {failed} of {companies.Count} companies.");
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "A job failed for company {Company}; the others went on")]
    private static partial void LogCompanyFailed(ILogger logger, Guid company, Exception exception);
}
