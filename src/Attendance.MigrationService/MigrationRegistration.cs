using Attendance.Infrastructure;
using Attendance.Infrastructure.Demo;

namespace Attendance.MigrationService;

internal static class MigrationRegistration
{
    private const string AdminConnectionName = "attendance";

    public static IServiceCollection AddDatabaseMigration(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        var connectionString = configuration.GetConnectionString(AdminConnectionName)
            ?? throw new InvalidOperationException($"ConnectionStrings:{AdminConnectionName} is missing.");

        services.AddInfrastructure(connectionString);
        foreach (var login in new[] { DatabaseLoginOptions.Api, DatabaseLoginOptions.Worker })
        {
            services.AddOptions<DatabaseLoginOptions>(login)
                .Bind(configuration.GetSection(DatabaseLoginOptions.SectionPrefix + login))
                .Validate(
                    options => (string.IsNullOrEmpty(options.Password) && options.ClientId is null) || !string.IsNullOrWhiteSpace(options.Name),
                    $"{DatabaseLoginOptions.SectionPrefix}{login}:Name is required when a password or a client id is set.")
                .Validate(
                    options => string.IsNullOrEmpty(options.Password) || options.ClientId is null,
                    $"{DatabaseLoginOptions.SectionPrefix}{login} takes a password or a client id, not both.")
                .ValidateOnStart();
        }

        services.AddOptions<OperatorOptions>()
            .Bind(configuration.GetSection(OperatorOptions.SectionName))
            .Validate(
                options => environment.IsDevelopment()
                    || !string.Equals(options.SignInName?.Trim(), OperatorOptions.DefaultSignInName, StringComparison.OrdinalIgnoreCase),
                $"{OperatorOptions.SectionName}:SignInName must not be the default {OperatorOptions.DefaultSignInName} outside Development, because anyone who knows the name can keep the operator locked out.")
            .ValidateOnStart();
        services.AddDemoOptions(configuration);
        services.AddDemoAccounts();
        services.AddScoped<LoginBootstrapper>();
        services.AddScoped<OperatorBootstrapper>();
        services.AddScoped<DatabaseMigrator>();

        return services;
    }
}
