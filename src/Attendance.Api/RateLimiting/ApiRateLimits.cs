using System.Globalization;
using System.Threading.RateLimiting;
using Attendance.Api.Auth;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace Attendance.Api.RateLimiting;

public static class ApiRateLimits
{
    private const string Unlimited = "unlimited";
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    public static IServiceCollection AddApiRateLimits(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<ClockingLimits>()
            .Bind(configuration.GetSection(ClockingLimits.SectionName))
            .Validate(limits => limits.ActionsPerUserPerMinute > 0 && limits.ActionsPerCompanyPerMinute > 0, "Clocking limits must be positive.")
            .ValidateOnStart();
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = RejectAsync;
            options.GlobalLimiter = PartitionedRateLimiter.CreateChained(
                PartitionedRateLimiter.Create<HttpContext, string>(context =>
                    ClockActionPartition(context, "user", principal => SessionFacts.User(principal).Value, limits => limits.ActionsPerUserPerMinute)),
                PartitionedRateLimiter.Create<HttpContext, string>(context =>
                    ClockActionPartition(context, "company", principal => SessionFacts.Company(principal), limits => limits.ActionsPerCompanyPerMinute)));
        });
        return services;
    }

    private static RateLimitPartition<string> ClockActionPartition(
        HttpContext context,
        string scope,
        Func<System.Security.Claims.ClaimsPrincipal, Guid?> owner,
        Func<ClockingLimits, int> permits)
    {
        if (context.GetEndpoint()?.Metadata.GetMetadata<ClockAction>() is null
            || context.User.Identity?.IsAuthenticated != true
            || owner(context.User) is not { } id)
        {
            return RateLimitPartition.GetNoLimiter(Unlimited);
        }

        var limit = permits(context.RequestServices.GetRequiredService<IOptions<ClockingLimits>>().Value);
        return RateLimitPartition.GetFixedWindowLimiter(
            string.Create(CultureInfo.InvariantCulture, $"{scope}:{id:N}"),
            _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = Window, QueueLimit = 0 });
    }

    private static async ValueTask RejectAsync(OnRejectedContext context, CancellationToken cancellationToken)
    {
        var wait = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter) ? retryAfter : Window;
        context.HttpContext.Response.Headers.RetryAfter = ((int)Math.Ceiling(wait.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
        await Problems.Of(StatusCodes.Status429TooManyRequests, "rate-limited", "Too many requests; try again shortly.").ExecuteAsync(context.HttpContext);
    }
}
