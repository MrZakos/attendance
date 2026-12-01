using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Logging;
using OpenTelemetry.Exporter;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace Attendance.ServiceDefaults;

public static class ServiceDefaultsExtensions
{
    private const string LiveTag = "live";
    private const string HealthPath = "/health";
    private const string AlivePath = "/alive";
    private const string OtlpEndpointKey = "OTEL_EXPORTER_OTLP_ENDPOINT";
    private const string PrometheusEndpointKey = "Observability:PrometheusOtlpEndpoint";
    private const string PrometheusExporter = "prometheus";
    private const string AttendanceMeters = "Attendance.*";
    private const string AttendanceSources = "Attendance.*";
    private const double DevelopmentTraceRatio = 1.0;
    private const double ProductionTraceRatio = 0.1;
    private static readonly string[] LiveTags = [LiveTag];

    public static TBuilder AddServiceDefaults<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Logging.AddSimpleConsole(options => options.SingleLine = true);
        builder.ConfigureTelemetry();

        builder.Services.AddHealthChecks().AddCheck("self", () => HealthCheckResult.Healthy(), LiveTags);
        builder.Services.Configure<KestrelServerOptions>(options => options.AddServerHeader = false);
        builder.Services.AddServiceDiscovery();
        builder.Services.ConfigureHttpClientDefaults(http =>
        {
            http.AddStandardResilienceHandler(options => options.Retry.DisableForUnsafeHttpMethods());
            http.AddServiceDiscovery();
        });

        return builder;
    }

    public static WebApplication MapDefaultEndpoints(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapHealthChecks(HealthPath).AllowAnonymous().DisableRateLimiting().DisableHttpMetrics();
        app.MapHealthChecks(AlivePath, new HealthCheckOptions { Predicate = registration => registration.Tags.Contains(LiveTag) })
            .AllowAnonymous()
            .DisableRateLimiting()
            .DisableHttpMetrics();

        return app;
    }

    private static void ConfigureTelemetry<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        var toDashboard = !string.IsNullOrWhiteSpace(builder.Configuration[OtlpEndpointKey]);
        var prometheus = builder.Configuration[PrometheusEndpointKey];
        var telemetry = builder.Services.AddOpenTelemetry()
            .WithLogging(
                logging =>
                {
                    if (toDashboard)
                    {
                        logging.AddOtlpExporter();
                    }
                },
                options =>
                {
                    options.IncludeFormattedMessage = true;
                    options.IncludeScopes = true;
                })
            .WithMetrics(metrics =>
            {
                metrics
                    .AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
                    .AddRuntimeInstrumentation()
                    .AddMeter(AttendanceMeters);
                if (toDashboard)
                {
                    metrics.AddOtlpExporter();
                }

                if (!string.IsNullOrWhiteSpace(prometheus))
                {
                    metrics.AddOtlpExporter(PrometheusExporter, (exporter, reader) =>
                    {
                        exporter.Endpoint = new Uri(prometheus);
                        exporter.Protocol = OtlpExportProtocol.HttpProtobuf;
                        exporter.Headers = string.Empty;
                        reader.TemporalityPreference = MetricReaderTemporalityPreference.Cumulative;
                    });
                }
            });

        if (!toDashboard)
        {
            return;
        }

        var traceRatio = builder.Environment.IsDevelopment() ? DevelopmentTraceRatio : ProductionTraceRatio;
        telemetry.WithTracing(tracing => tracing
            .AddSource(builder.Environment.ApplicationName, AttendanceSources)
            .SetSampler(new ParentBasedSampler(new TraceIdRatioBasedSampler(traceRatio)))
            .AddAspNetCoreInstrumentation(options => options.Filter = context => !IsHealthProbe(context.Request.Path))
            .AddHttpClientInstrumentation()
            .AddOtlpExporter());
    }

    private static bool IsHealthProbe(PathString path) =>
        path.StartsWithSegments(HealthPath, StringComparison.OrdinalIgnoreCase)
        || path.StartsWithSegments(AlivePath, StringComparison.OrdinalIgnoreCase);
}
