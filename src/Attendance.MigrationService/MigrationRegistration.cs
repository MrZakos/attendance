using Attendance.Infrastructure;
using Attendance.Infrastructure.Demo;

namespace Attendance.MigrationService;

internal static class MigrationRegistration
{
    private const string AdminConnectionName = "attendance";

    public static IServiceCollection AddDatabaseMigration(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(AdminConnectionName)
            ?? throw new InvalidOperationException($"ConnectionStrings:{AdminConnectionName} is missing.");

        services.AddInfrastructure(connectionString);
        services.AddOptions<ApiLoginOptions>()
            .Bind(configuration.GetSection(ApiLoginOptions.SectionName))
            .Validate(
                options => string.IsNullOrEmpty(options.Password) || !string.IsNullOrWhiteSpace(options.Name),
                $"{ApiLoginOptions.SectionName}:Name is required when a password is set.")
            .ValidateOnStart();
        services.AddOptions<OperatorOptions>().Bind(configuration.GetSection(OperatorOptions.SectionName));
        services.AddOptions<DemoOptions>().Bind(configuration.GetSection(DemoOptions.SectionName));
        services.AddDemoAccounts();
        services.AddScoped<ApiLoginBootstrapper>();
        services.AddScoped<OperatorBootstrapper>();
        services.AddScoped<DatabaseMigrator>();

        return services;
    }
}
