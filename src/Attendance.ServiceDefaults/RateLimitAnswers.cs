using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;

namespace Attendance.ServiceDefaults;

public static class RateLimitAnswers
{
    public const string Code = "rate-limited";
    public const string Title = "Too many requests; try again shortly.";
    private const double ShortestWaitSeconds = 1;

    public static Func<OnRejectedContext, CancellationToken, ValueTask> Reject(TimeSpan fallbackWait) =>
        async (context, _) =>
        {
            ArgumentNullException.ThrowIfNull(context);

            var wait = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter) ? retryAfter : fallbackWait;
            context.HttpContext.Response.Headers.RetryAfter =
                ((int)Math.Ceiling(Math.Max(wait.TotalSeconds, ShortestWaitSeconds))).ToString(CultureInfo.InvariantCulture);
            await TypedResults.Problem(
                    statusCode: StatusCodes.Status429TooManyRequests,
                    title: Title,
                    extensions: new Dictionary<string, object?>(StringComparer.Ordinal) { ["code"] = Code })
                .ExecuteAsync(context.HttpContext);
        };
}
