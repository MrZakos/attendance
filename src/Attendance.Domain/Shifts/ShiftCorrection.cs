using Attendance.Domain.Identity;

namespace Attendance.Domain.Shifts;

public sealed class ShiftCorrection
{
    public const int LongestReason = 500;

    public ShiftCorrection(
        ShiftCorrectionId id,
        TenantId tenantId,
        ShiftId shiftId,
        ShiftCorrectionKind kind,
        string? before,
        string after,
        string reason,
        UserId actorUserId,
        DateTimeOffset createdAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(after);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(reason.Length, LongestReason, nameof(reason));
        Id = id;
        TenantId = tenantId;
        ShiftId = shiftId;
        Kind = kind;
        Before = before;
        After = after;
        Reason = reason;
        ActorUserId = actorUserId;
        CreatedAtUtc = createdAtUtc;
    }

    public ShiftCorrectionId Id { get; }

    public TenantId TenantId { get; }

    public ShiftId ShiftId { get; }

    public ShiftCorrectionKind Kind { get; }

    public string? Before { get; }

    public string After { get; }

    public string Reason { get; }

    public UserId ActorUserId { get; }

    public DateTimeOffset CreatedAtUtc { get; }
}
