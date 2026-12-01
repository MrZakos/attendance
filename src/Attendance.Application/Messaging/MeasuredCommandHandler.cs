namespace Attendance.Application.Messaging;

internal sealed class MeasuredCommandHandler<TCommand, TResult>(ICommandHandler<TCommand, TResult> inner, HandlerTelemetry telemetry)
    : ICommandHandler<TCommand, TResult>
{
    private static readonly string Name = typeof(TCommand).Name;

    public Task<TResult> HandleAsync(TCommand command, CancellationToken cancellationToken) =>
        telemetry.MeasureAsync(Name, () => inner.HandleAsync(command, cancellationToken));
}
