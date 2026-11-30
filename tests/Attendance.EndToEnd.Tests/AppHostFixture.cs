using System.Security.Cryptography;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;
using Attendance.EndToEnd.Tests;
using Attendance.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;

[assembly: AssemblyFixture(typeof(AppHostFixture))]

namespace Attendance.EndToEnd.Tests;

public sealed class AppHostFixture : IAsyncLifetime
{
    public const string ApiLogin = "attendance_api";
    private const int PasswordRandomBytes = 18;
    private static readonly TimeSpan StartupTimeout = TimeSpan.FromMinutes(10);
    private readonly string _apiPassword = $"Aa1{Convert.ToHexString(RandomNumberGenerator.GetBytes(PasswordRandomBytes))}";
    private DistributedApplication? _application;
    private string? _adminConnectionString;
    private ServiceProvider? _appServices;
    private ServiceProvider? _adminServices;

    public DistributedApplication Application => _application ?? throw NotStarted();

    public string AdminConnectionString => _adminConnectionString ?? throw NotStarted();

    public ServiceProvider AppServices => _appServices ?? throw NotStarted();

    public ServiceProvider AdminServices => _adminServices ?? throw NotStarted();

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

    public async ValueTask InitializeAsync()
    {
        using var startup = new CancellationTokenSource(StartupTimeout);
        var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.Attendance_AppHost>(
            [$"Parameters:sql-api-password={_apiPassword}"],
            startup.Token);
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

        _adminConnectionString = await _application.GetConnectionStringAsync("attendance", startup.Token)
            ?? throw new InvalidOperationException("The database has no connection string.");
        _appServices = Persistence(ApiConnectionString());
        _adminServices = Persistence(AdminConnectionString);
    }

    public async ValueTask DisposeAsync()
    {
        if (_appServices is not null)
        {
            await _appServices.DisposeAsync();
        }

        if (_adminServices is not null)
        {
            await _adminServices.DisposeAsync();
        }

        if (_application is not null)
        {
            await _application.DisposeAsync();
        }
    }

    public static ServiceProvider Persistence(string connectionString) =>
        new ServiceCollection().AddPersistence(connectionString).BuildServiceProvider(validateScopes: true);

    private static InvalidOperationException NotStarted() => new("The AppHost has not started.");
}
