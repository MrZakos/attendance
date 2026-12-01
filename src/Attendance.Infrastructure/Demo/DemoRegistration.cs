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
}
