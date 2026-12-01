namespace Attendance.Infrastructure.Accounts;

public sealed class PlatformAuditEvent
{
    public Guid Id { get; set; }

    public DateTimeOffset At { get; set; }

    public string Actor { get; set; } = string.Empty;

    public string Action { get; set; } = string.Empty;

    public string Entity { get; set; } = string.Empty;

    public string Data { get; set; } = string.Empty;

    public string? CorrelationId { get; set; }
}
