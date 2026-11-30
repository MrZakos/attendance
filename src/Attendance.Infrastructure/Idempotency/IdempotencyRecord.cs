using Attendance.Domain.Identity;

namespace Attendance.Infrastructure.Idempotency;

internal sealed class IdempotencyRecord
{
    public TenantId TenantId { get; set; }

    public UserId UserId { get; set; }

    public Guid Key { get; set; }

    public string RequestHash { get; set; } = string.Empty;

    public Guid ClaimToken { get; set; }

    public DateTime ClaimedAtUtc { get; set; }

    public IdempotencyStatus Status { get; set; }

    public int? ResponseStatusCode { get; set; }

    public string? ResponseBody { get; set; }

    public DateTime ExpiresAtUtc { get; set; }
}
