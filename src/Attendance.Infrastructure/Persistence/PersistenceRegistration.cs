using Attendance.Application.Identity;
using Attendance.Application.Idempotency;
using Attendance.Application.Persistence;
using Attendance.Application.Tenancy;
using Attendance.Infrastructure.Identity;
using Attendance.Infrastructure.Idempotency;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Attendance.Infrastructure.Persistence;

public static class PersistenceRegistration
{
    public static IServiceCollection AddPersistence(this IServiceCollection services, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        services.AddSingleton<TenantSessionContextInterceptor>();
        services.AddSingleton(provider => new TenantDbContextFactory(
            new DbContextOptionsBuilder<AttendanceDbContext>()
                .UseAttendanceSqlServer(connectionString)
                .AddInterceptors(provider.GetRequiredService<TenantSessionContextInterceptor>())
                .UseLoggerFactory(provider.GetService<ILoggerFactory>())
                .Options));

        services.AddScoped<TenantContext>();
        services.AddScoped<ITenantContext>(provider => provider.GetRequiredService<TenantContext>());
        services.AddScoped(provider => provider.GetRequiredService<TenantDbContextFactory>().CreateFor(
            provider.GetRequiredService<ITenantContext>().TenantId
                ?? throw new InvalidOperationException("No company is set for this request.")));
        services.AddScoped<IUnitOfWork, EfUnitOfWork>();
        services.AddScoped<IIdempotencyStore, SqlIdempotencyStore>();
        services.AddSingleton<IIdGenerator, SqlServerSequentialIdGenerator>();

        services.AddHealthChecks().AddCheck<DatabaseHealthCheck>(DatabaseHealthCheck.Name);

        return services;
    }
}
