using System.Threading.RateLimiting;
using Attendance.ServiceDefaults;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Options;
using Yarp.ReverseProxy.Configuration;
using Yarp.ReverseProxy.Forwarder;
using Yarp.ReverseProxy.Transforms;

namespace Attendance.Gateway;

public static class GatewayRegistration
{
    public const string AssetsPath = "/assets";
    private const string AssetsPartition = "assets";
    private static readonly TimeSpan HstsMaxAge = TimeSpan.FromDays(365);
    public const string ApiAddressKey = "Gateway:ApiAddress";
    public const string TrustedProxySection = "Ingress";
    public const string TrustedNetworksKey = $"{TrustedProxySection}:{TrustedForwarding.NetworksKey}";
    public const string BodyTooLargeCode = "request-too-large";
    public const string UnsupportedMediaTypeCode = "unsupported-media-type";
    public const string TimeoutCode = "gateway-timeout";
    private const string DefaultApiAddress = "https+http://api";
    private const string ApiRoute = "api";
    private const string ApiCluster = "api";
    private const string ImportRoute = "api-import";
    private const string ImportCluster = "api-import";
    private const string ImportPath = "/api/{version}/employees/import";
    private const string ImportTimeoutPolicy = "gateway-import";
    private const string EveryRequest = "all";
    private const string GrpcContent = "application/grpc";
    private const string TimeoutPolicy = "gateway";
    private static readonly TimeSpan ProxyGrace = TimeSpan.FromSeconds(5);
    private const string TimeoutBody = "{\"title\":\"The request took too long.\",\"status\":504,\"code\":\"" + TimeoutCode + "\"}";
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan UploadGracePeriod = TimeSpan.FromSeconds(5);

    public static WebApplicationBuilder AddGateway(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var section = builder.Configuration.GetSection(GatewayLimits.SectionName);
        var limits = section.Get<GatewayLimits>() ?? new GatewayLimits();
        builder.Services.AddOptions<GatewayLimits>().Bind(section).Validate(options => options.IsValid(), "Gateway limits must be positive, and the import time limit no shorter than the request time limit.").ValidateOnStart();
        builder.Services.AddOptions<KestrelServerOptions>().Configure<IOptions<GatewayLimits>>((kestrel, options) =>
        {
            kestrel.Limits.MaxRequestBodySize = options.Value.MaxRequestBodyBytes;
            kestrel.Limits.MinRequestBodyDataRate = new MinDataRate(options.Value.MinRequestBodyBytesPerSecond, UploadGracePeriod);
        });
        builder.Services.AddProblemDetails();
        builder.Services.AddRequestTimeouts(options =>
        {
            options.AddPolicy(TimeoutPolicy, TimeoutAfter(limits.RequestTimeout));
            options.AddPolicy(ImportTimeoutPolicy, TimeoutAfter(limits.ImportRequestTimeout));
        });
        builder.Services.AddTrustedForwarding(builder.Configuration, TrustedProxySection, builder.Environment.IsDevelopment());
        builder.Services.AddHsts(options => options.MaxAge = HstsMaxAge);
        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = RateLimitAnswers.Reject(Second);
            options.GlobalLimiter = PartitionedRateLimiter.CreateChained(
                PartitionedRateLimiter.Create<HttpContext, string>(TokensPerAddress),
                PartitionedRateLimiter.Create<HttpContext, string>(InFlightPerAddress),
                PartitionedRateLimiter.Create<HttpContext, string>(InFlight));
        });
        builder.Services.AddReverseProxy()
            .LoadFromMemory(
                [Route(ApiRoute, ApiCluster, "{**path}", TimeoutPolicy), Route(ImportRoute, ImportCluster, ImportPath, ImportTimeoutPolicy)],
                [
                    Cluster(ApiCluster, builder.Configuration[ApiAddressKey] ?? DefaultApiAddress, limits.RequestTimeout),
                    Cluster(ImportCluster, builder.Configuration[ApiAddressKey] ?? DefaultApiAddress, limits.ImportRequestTimeout),
                ])
            .AddTransforms(transforms => transforms.AddXForwarded(ForwardedTransformActions.Set))
            .AddServiceDiscoveryDestinationResolver();
        return builder;
    }

    public static WebApplication MapGateway(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.Use(NoSniff);
        app.UseForwardedHeaders();
        if (!app.Environment.IsDevelopment())
        {
            app.UseHsts();
        }

        app.UseRateLimiter();
        app.Use(CheckBodies);
        app.UseRequestTimeouts();
        app.MapDefaultEndpoints();
        app.MapReverseProxy(proxy =>
        {
            proxy.Use(AnswerProxyFailures);
            proxy.UseSessionAffinity();
            proxy.UseLoadBalancing();
            proxy.UsePassiveHealthChecks();
        });
        return app;
    }

    private static RequestTimeoutPolicy TimeoutAfter(TimeSpan timeout) => new()
    {
        Timeout = timeout,
        TimeoutStatusCode = StatusCodes.Status504GatewayTimeout,
        WriteTimeoutResponse = WriteTimeoutAsync,
    };

    private static RouteConfig Route(string id, string cluster, string path, string timeoutPolicy) => new()
    {
        RouteId = id,
        ClusterId = cluster,
        Match = new RouteMatch { Path = path },
        TimeoutPolicy = timeoutPolicy,
    };

    private static ClusterConfig Cluster(string id, string address, TimeSpan timeout) => new()
    {
        ClusterId = id,
        HttpRequest = new ForwarderRequestConfig { ActivityTimeout = timeout + ProxyGrace },
        Destinations = new Dictionary<string, DestinationConfig>(StringComparer.Ordinal) { [ApiCluster] = new() { Address = address } },
    };

    private static async Task AnswerProxyFailures(HttpContext context, Func<Task> next)
    {
        await next();
        if (context.Response.HasStarted)
        {
            return;
        }

        if (context.Features.Get<IHttpRequestTimeoutFeature>() is { RequestTimeoutToken.IsCancellationRequested: true } timeout)
        {
            throw new OperationCanceledException(timeout.RequestTimeoutToken);
        }

        if (BodyTooLarge(context.GetForwarderErrorFeature()?.Exception))
        {
            await Refuse(context, StatusCodes.Status413PayloadTooLarge, BodyTooLargeCode, "The request body is too large.");
        }
    }

    private static bool BodyTooLarge(Exception? exception) => exception switch
    {
        Microsoft.AspNetCore.Http.BadHttpRequestException { StatusCode: StatusCodes.Status413PayloadTooLarge } => true,
        AggregateException aggregate => aggregate.InnerExceptions.Any(BodyTooLarge),
        { InnerException: { } inner } => BodyTooLarge(inner),
        _ => false,
    };

    private static Task WriteTimeoutAsync(HttpContext context)
    {
        context.Response.ContentType = "application/problem+json";
        return context.Response.WriteAsync(TimeoutBody, CancellationToken.None);
    }

    private static Task CheckBodies(HttpContext context, RequestDelegate next)
    {
        var request = context.Request;
        if (request.ContentType?.StartsWith(GrpcContent, StringComparison.OrdinalIgnoreCase) == true)
        {
            return Refuse(context, StatusCodes.Status415UnsupportedMediaType, UnsupportedMediaTypeCode, "This content type is not accepted.");
        }

        var limit = Limits(context).MaxRequestBodyBytes;
        var largest = SignInRequests.Include(request.Path) ? Math.Min(SignInRequests.LargestBody, limit) : limit;
        if (request.ContentLength > largest)
        {
            return Refuse(context, StatusCodes.Status413PayloadTooLarge, BodyTooLargeCode, "The request body is too large.");
        }

        if (largest < limit && context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } bodySize)
        {
            bodySize.MaxRequestBodySize = largest;
        }

        return next(context);
    }

    private static Task Refuse(HttpContext context, int status, string code, string title) =>
        TypedResults.Problem(statusCode: status, title: title, extensions: new Dictionary<string, object?>(StringComparer.Ordinal) { ["code"] = code })
            .ExecuteAsync(context);

    private static Task NoSniff(HttpContext context, RequestDelegate next)
    {
        context.Response.OnStarting(() =>
        {
            context.Response.Headers.XContentTypeOptions = "nosniff";
            return Task.CompletedTask;
        });
        return next(context);
    }

    private static bool ReadsAnAsset(HttpContext context) =>
        (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method))
        && context.Request.Path.StartsWithSegments(AssetsPath, StringComparison.OrdinalIgnoreCase);

    private static RateLimitPartition<string> TokensPerAddress(HttpContext context)
    {
        if (ReadsAnAsset(context))
        {
            return RateLimitPartition.GetNoLimiter(AssetsPartition);
        }

        var limits = Limits(context);
        return RateLimitPartition.GetTokenBucketLimiter(
            ClientAddress.PartitionKey(context.Connection.RemoteIpAddress),
            _ => new TokenBucketRateLimiterOptions
            {
                TokenLimit = limits.TokensPerAddress,
                TokensPerPeriod = limits.TokensPerPeriod,
                ReplenishmentPeriod = limits.TokenPeriod,
                QueueLimit = 0,
                AutoReplenishment = true,
            });
    }

    private static RateLimitPartition<string> InFlightPerAddress(HttpContext context)
    {
        var limits = Limits(context);
        return RateLimitPartition.GetConcurrencyLimiter(
            ClientAddress.PartitionKey(context.Connection.RemoteIpAddress),
            _ => new ConcurrencyLimiterOptions { PermitLimit = limits.ConcurrentRequestsPerAddress, QueueLimit = 0 });
    }

    private static RateLimitPartition<string> InFlight(HttpContext context)
    {
        var limits = Limits(context);
        return RateLimitPartition.GetConcurrencyLimiter(
            EveryRequest,
            _ => new ConcurrencyLimiterOptions { PermitLimit = limits.ConcurrentRequests, QueueLimit = 0 });
    }

    private static GatewayLimits Limits(HttpContext context) =>
        context.RequestServices.GetRequiredService<IOptions<GatewayLimits>>().Value;
}
