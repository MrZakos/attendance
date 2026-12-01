namespace Attendance.Application.Messaging;

internal sealed class MeasuredQueryHandler<TQuery, TResult>(IQueryHandler<TQuery, TResult> inner, HandlerTelemetry telemetry)
    : IQueryHandler<TQuery, TResult>
{
    private static readonly string Name = typeof(TQuery).Name;

    public Task<TResult> HandleAsync(TQuery query, CancellationToken cancellationToken) =>
        telemetry.MeasureAsync(Name, () => inner.HandleAsync(query, cancellationToken));
}
