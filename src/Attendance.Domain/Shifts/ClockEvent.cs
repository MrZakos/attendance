using Attendance.Domain.Identity;

namespace Attendance.Domain.Shifts;

public sealed class ClockEvent
{
    public ClockEvent(
        ClockEventId id,
        TenantId tenantId,
        EmployeeId employeeId,
        ShiftId shiftId,
        ClockEventKind kind,
        DateTimeOffset occurredAt,
        string timeZoneId,
        string provider,
        TimeSpan roundTrip,
        string providerResponse,
        Guid idempotencyKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(timeZoneId);
        ArgumentException.ThrowIfNullOrWhiteSpace(provider);
        ArgumentException.ThrowIfNullOrWhiteSpace(providerResponse);
        ArgumentOutOfRangeException.ThrowIfLessThan(roundTrip, TimeSpan.Zero);

        Id = id;
        TenantId = tenantId;
        EmployeeId = employeeId;
        ShiftId = shiftId;
        Kind = kind;
        OccurredAt = occurredAt;
        TimeZoneId = timeZoneId;
        Provider = provider;
        RoundTrip = roundTrip;
        ProviderResponse = providerResponse;
        IdempotencyKey = idempotencyKey;
    }

    public ClockEventId Id { get; }

    public TenantId TenantId { get; }

    public EmployeeId EmployeeId { get; }

    public ShiftId ShiftId { get; }

    public ClockEventKind Kind { get; }

    public DateTimeOffset OccurredAt { get; }

    public string TimeZoneId { get; }

    public string Provider { get; }

    public TimeSpan RoundTrip { get; }

    public string ProviderResponse { get; }

    public Guid IdempotencyKey { get; }
}
