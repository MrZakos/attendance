using System.Globalization;
using System.Security.Cryptography;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;
using Attendance.EndToEnd.Tests;
using Attendance.Infrastructure;
using Attendance.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;

[assembly: AssemblyFixture(typeof(AppHostFixture))]

namespace Attendance.EndToEnd.Tests;

public sealed class AppHostFixture : IAsyncLifetime
{
    public const string ApiLogin = "attendance_api";
    public const string WorkerLogin = "attendance_worker";
    public const string OperatorSignInName = "operator@platform";
    public const int ClockActionsPerUserPerMinute = 12;
    public const int ClockActionsPerCompanyPerMinute = 20;
    private const int PasswordRandomBytes = 18;
    private const int OperatorCodeRandomBytes = 12;
    public static readonly TimeSpan SecurityStampInterval = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan SessionIdleTimeout = TimeSpan.FromHours(12);
    private static readonly TimeSpan StartupTimeout = TimeSpan.FromMinutes(10);
    private readonly string _apiPassword = $"Aa1{Convert.ToHexString(RandomNumberGenerator.GetBytes(PasswordRandomBytes))}";
    private readonly string _workerPassword = $"Ww1{Convert.ToHexString(RandomNumberGenerator.GetBytes(PasswordRandomBytes))}";
    private readonly string _grafanaPassword = $"Gg1{Convert.ToHexString(RandomNumberGenerator.GetBytes(PasswordRandomBytes))}";
    private readonly SemaphoreSlim _operatorGate = new(1, 1);
    private DistributedApplication? _application;
    private string? _adminConnectionString;
    private ServiceProvider? _appServices;
    private ServiceProvider? _adminServices;
    private ServiceProvider? _accountServices;
    private BrowserClient? _operator;
    private FakeTimeSources? _timeSources;

    public string OperatorActivationCode { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(OperatorCodeRandomBytes));

    public DistributedApplication Application => _application ?? throw NotStarted();

    public string AdminConnectionString => _adminConnectionString ?? throw NotStarted();

    public ServiceProvider AppServices => _appServices ?? throw NotStarted();

    public ServiceProvider AdminServices => _adminServices ?? throw NotStarted();

    public ServiceProvider AccountServices => _accountServices ?? throw NotStarted();

    public Uri ApiAddress => Application.GetEndpoint("api", "http");

    public Uri GatewayAddress => Application.GetEndpoint("gateway", "http");

    public Uri PrometheusAddress => Application.GetEndpoint("prometheus", "http");

    public Uri GrafanaAddress => Application.GetEndpoint("grafana", "http");

    public string GrafanaAdminPassword => _grafanaPassword;

    public FakeTimeSources TimeSources => _timeSources ?? throw NotStarted();

    public string WorkerConnectionString() =>
        new SqlConnectionStringBuilder(AdminConnectionString) { UserID = WorkerLogin, Password = _workerPassword }.ConnectionString;

    public string ApiConnectionString(string? applicationName = null, int? maxPoolSize = null)
    {
        var connection = new SqlConnectionStringBuilder(AdminConnectionString)
        {
            UserID = ApiLogin,
            Password = _apiPassword,
        };
        if (applicationName is not null)
        {
            connection.ApplicationName = applicationName;
        }

        if (maxPoolSize is { } size)
        {
            connection.MaxPoolSize = size;
        }

        return connection.ConnectionString;
    }

    public BrowserClient NewBrowser() => new(GatewayAddress);

    public async Task<BrowserClient> OperatorAsync(CancellationToken cancellationToken)
    {
        await _operatorGate.WaitAsync(cancellationToken);
        try
        {
            if (_operator is null)
            {
                var browser = NewBrowser();
                await browser.ActivateAsync(OperatorSignInName, OperatorActivationCode, People.Password, cancellationToken);
                (await browser.SignInAsync(OperatorSignInName, People.Password, cancellationToken)).ShouldBe(BrowserClient.EnrolMfa);
                await browser.EnrolAuthenticatorAsync(cancellationToken);
                _operator = browser;
            }

            return _operator;
        }
        finally
        {
            _operatorGate.Release();
        }
    }

    public async ValueTask InitializeAsync()
    {
        using var startup = new CancellationTokenSource(StartupTimeout);
        _timeSources = await FakeTimeSources.StartAsync(startup.Token);
        var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.Attendance_AppHost>(
            [$"Parameters:sql-api-password={_apiPassword}", $"Parameters:sql-worker-password={_workerPassword}", $"Parameters:operator-activation-code={OperatorActivationCode}", $"Parameters:grafana-admin-password={_grafanaPassword}", "Web:DevServer=false"],
            startup.Token);
        var api = (IResourceWithEnvironment)builder.Resources.Single(resource => string.Equals(resource.Name, "api", StringComparison.Ordinal));
        builder.CreateResourceBuilder(api)
            .WithEnvironment("Auth__SignInAttemptsPerMinute", "100000")
            .WithEnvironment("Auth__SecurityStampInterval", SecurityStampInterval.ToString("c", CultureInfo.InvariantCulture))
            .WithEnvironment("Auth__SessionIdleTimeout", SessionIdleTimeout.ToString("c", CultureInfo.InvariantCulture))
            .WithEnvironment("TimeSources__TimeNowBaseAddress", _timeSources.TimeNowBaseAddress.ToString())
            .WithEnvironment("TimeSources__TimeFooBaseAddress", _timeSources.TimeFooBaseAddress.ToString())
            .WithEnvironment("TrustedClock__FailuresBeforeRest", "1000000")
            .WithEnvironment("Clocking__ActionsPerUserPerMinute", ClockActionsPerUserPerMinute.ToString(CultureInfo.InvariantCulture))
            .WithEnvironment("Clocking__ActionsPerCompanyPerMinute", ClockActionsPerCompanyPerMinute.ToString(CultureInfo.InvariantCulture))
            .WithEnvironment("OTEL_METRIC_EXPORT_INTERVAL", "1000");
        var gateway = (IResourceWithEnvironment)builder.Resources.Single(resource => string.Equals(resource.Name, "gateway", StringComparison.Ordinal));
        builder.CreateResourceBuilder(gateway)
            .WithEnvironment("Gateway__RateLimits__TokensPerAddress", "1000000")
            .WithEnvironment("Gateway__RateLimits__TokensPerPeriod", "1000000")
            .WithEnvironment("Gateway__RateLimits__ConcurrentRequestsPerAddress", "100000")
            .WithEnvironment("OTEL_METRIC_EXPORT_INTERVAL", "1000");
        var worker = (IResourceWithEnvironment)builder.Resources.Single(resource => string.Equals(resource.Name, "worker", StringComparison.Ordinal));
        builder.CreateResourceBuilder(worker)
            .WithEnvironment("Jobs__Enabled", "false")
            .WithEnvironment("OTEL_METRIC_EXPORT_INTERVAL", "1000");
        _application = await builder.BuildAsync(startup.Token);
        await _application.StartAsync(startup.Token);

        var notifications = _application.ResourceNotifications;
        var migrations = await notifications.WaitForResourceAsync(
            "migrations",
            resource => KnownResourceStates.TerminalStates.Contains(resource.Snapshot.State?.Text, StringComparer.Ordinal),
            startup.Token);
        if (migrations.Snapshot.ExitCode is not 0)
        {
            throw new InvalidOperationException($"The migrator ended in state {migrations.Snapshot.State?.Text} with exit code {migrations.Snapshot.ExitCode}.");
        }

        await notifications.WaitForResourceHealthyAsync("api", startup.Token);
        await notifications.WaitForResourceHealthyAsync("worker", startup.Token);
        await notifications.WaitForResourceHealthyAsync("gateway", startup.Token);
        await notifications.WaitForResourceHealthyAsync("prometheus", startup.Token);
        await notifications.WaitForResourceHealthyAsync("grafana", startup.Token);

        _adminConnectionString = await _application.GetConnectionStringAsync("attendance", startup.Token)
            ?? throw new InvalidOperationException("The database has no connection string.");
        _appServices = Persistence(ApiConnectionString());
        _adminServices = Persistence(AdminConnectionString);
        _accountServices = new ServiceCollection().AddLogging().AddInfrastructure(AdminConnectionString).Services.BuildServiceProvider(validateScopes: true);
    }

    public async ValueTask DisposeAsync()
    {
        _operator?.Dispose();
        _operatorGate.Dispose();
        foreach (var services in new[] { _appServices, _adminServices, _accountServices })
        {
            if (services is not null)
            {
                await services.DisposeAsync();
            }
        }

        if (_application is not null)
        {
            await _application.DisposeAsync();
        }

        if (_timeSources is not null)
        {
            await _timeSources.DisposeAsync();
        }
    }

    public static ServiceProvider Persistence(string connectionString) =>
        new ServiceCollection().AddPersistence(connectionString).BuildServiceProvider(validateScopes: true);

    private static InvalidOperationException NotStarted() => new("The AppHost has not started.");
}
