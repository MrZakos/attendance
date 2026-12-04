using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Attendance.Infrastructure.Demo;

public static class DemoRegistration
{
    public static IServiceCollection AddDemoAccounts(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton<DemoAccounts>();
        return services;
    }

    public static IServiceCollection AddDemoOptions(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<DemoOptions>().Bind(configuration.GetSection(DemoOptions.SectionName));
        return services;
    }
}
