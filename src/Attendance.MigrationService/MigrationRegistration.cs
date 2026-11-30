using Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Attendance.MigrationService;

internal static class MigrationRegistration
{
    private const string AdminConnectionName = "attendance";

    public static IServiceCollection AddDatabaseMigration(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(AdminConnectionName)
            ?? throw new InvalidOperationException($"ConnectionStrings:{AdminConnectionName} is missing.");

        services.AddDbContext<AttendanceDbContext>(options => options.UseAttendanceSqlServer(connectionString));
        services.AddOptions<ApiLoginOptions>()
            .Bind(configuration.GetSection(ApiLoginOptions.SectionName))
            .Validate(
                options => string.IsNullOrEmpty(options.Password) || !string.IsNullOrWhiteSpace(options.Name),
                $"{ApiLoginOptions.SectionName}:Name is required when a password is set.")
            .ValidateOnStart();
        services.AddScoped<ApiLoginBootstrapper>();
        services.AddScoped<DatabaseMigrator>();

        return services;
    }
}
