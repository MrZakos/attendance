using System.Threading.RateLimiting;
using Attendance.ServiceDefaults;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Options;
using Yarp.ReverseProxy.Configuration;
using Yarp.ReverseProxy.Transforms;

namespace Attendance.Gateway;

public static class GatewayRegistration
{
    public const string ApiAddressKey = "Gateway:ApiAddress";
    public const string BodyTooLargeCode = "request-too-large";
    private const string DefaultApiAddress = "https+http://api";
    private const string ApiRoute = "api";
    private const string ApiCluster = "api";
    private const string EveryRequest = "all";
    private const string Unlimited = "unlimited";
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    public static WebApplicationBuilder AddGateway(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.AddOptions<GatewayLimits>()
            .Bind(builder.Configuration.GetSection(GatewayLimits.SectionName))
            .Validate(
                limits => limits.TokensPerAddress > 0 && limits.TokensPerSecond > 0 && limits.ConcurrentRequests > 0 && limits.MaxRequestBodyBytes > 0,
                "Gateway limits must be positive.")
            .ValidateOnStart();
        builder.Services.AddOptions<KestrelServerOptions>()
            .Configure<IOptions<GatewayLimits>>((kestrel, limits) => kestrel.Limits.MaxRequestBodySize = limits.Value.MaxRequestBodyBytes);
        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = RateLimitAnswers.Reject(Second);
            options.GlobalLimiter = PartitionedRateLimiter.CreateChained(
                PartitionedRateLimiter.Create<HttpContext, string>(PerAddress),
                PartitionedRateLimiter.Create<HttpContext, string>(InFlight));
        });
        builder.Services.AddReverseProxy()
            .LoadFromMemory([ApiRoutes()], [ApiDestination(builder.Configuration[ApiAddressKey] ?? DefaultApiAddress)])
            .AddTransforms(transforms => transforms.AddXForwarded(ForwardedTransformActions.Set))
            .AddServiceDiscoveryDestinationResolver();
        return builder;
    }

    public static WebApplication MapGateway(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.Use(RefuseOversizedBodies);
        app.UseRateLimiter();
        app.MapDefaultEndpoints();
        app.MapReverseProxy();
        return app;
    }

    private static RouteConfig ApiRoutes() => new()
    {
        RouteId = ApiRoute,
        ClusterId = ApiCluster,
        Match = new RouteMatch { Path = "{**path}" },
    };

    private static ClusterConfig ApiDestination(string address) => new()
    {
        ClusterId = ApiCluster,
        Destinations = new Dictionary<string, DestinationConfig>(StringComparer.Ordinal) { [ApiCluster] = new() { Address = address } },
    };

    private static async Task RefuseOversizedBodies(HttpContext context, RequestDelegate next)
    {
        var limit = context.RequestServices.GetRequiredService<IOptions<GatewayLimits>>().Value.MaxRequestBodyBytes;
        if (context.Request.ContentLength > limit)
        {
            await TypedResults.Problem(
                    statusCode: StatusCodes.Status413PayloadTooLarge,
                    title: "The request body is too large.",
                    extensions: new Dictionary<string, object?>(StringComparer.Ordinal) { ["code"] = BodyTooLargeCode })
                .ExecuteAsync(context);
            return;
        }

        await next(context);
    }

    private static RateLimitPartition<string> PerAddress(HttpContext context)
    {
        if (ServiceDefaultsExtensions.IsHealthProbe(context.Request.Path))
        {
            return RateLimitPartition.GetNoLimiter(Unlimited);
        }

        var limits = Limits(context);
        return RateLimitPartition.GetTokenBucketLimiter(
            ClientAddress.PartitionKey(context.Connection.RemoteIpAddress),
            _ => new TokenBucketRateLimiterOptions
            {
                TokenLimit = limits.TokensPerAddress,
                TokensPerPeriod = limits.TokensPerSecond,
                ReplenishmentPeriod = Second,
                QueueLimit = 0,
                AutoReplenishment = true,
            });
    }

    private static RateLimitPartition<string> InFlight(HttpContext context)
    {
        if (ServiceDefaultsExtensions.IsHealthProbe(context.Request.Path))
        {
            return RateLimitPartition.GetNoLimiter(Unlimited);
        }

        var limits = Limits(context);
        return RateLimitPartition.GetConcurrencyLimiter(
            EveryRequest,
            _ => new ConcurrencyLimiterOptions { PermitLimit = limits.ConcurrentRequests, QueueLimit = 0 });
    }

    private static GatewayLimits Limits(HttpContext context) =>
        context.RequestServices.GetRequiredService<IOptions<GatewayLimits>>().Value;
}
