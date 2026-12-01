using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Attendance.Application.Messaging;

public static class MessagingRegistration
{
    public static IServiceCollection AddCommandHandler<TCommand, TResult, THandler>(this IServiceCollection services)
        where THandler : class, ICommandHandler<TCommand, TResult>
    {
        AddTelemetry(services);
        services.AddScoped<THandler>();
        services.AddScoped<ICommandHandler<TCommand, TResult>>(provider => new MeasuredCommandHandler<TCommand, TResult>(
            provider.GetRequiredService<THandler>(), provider.GetRequiredService<HandlerTelemetry>()));
        return services;
    }

    public static IServiceCollection AddQueryHandler<TQuery, TResult, THandler>(this IServiceCollection services)
        where THandler : class, IQueryHandler<TQuery, TResult>
    {
        AddTelemetry(services);
        services.AddScoped<THandler>();
        services.AddScoped<IQueryHandler<TQuery, TResult>>(provider => new MeasuredQueryHandler<TQuery, TResult>(
            provider.GetRequiredService<THandler>(), provider.GetRequiredService<HandlerTelemetry>()));
        return services;
    }

    private static void AddTelemetry(IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<HandlerTelemetry>();
    }
}
