namespace Attendance.Infrastructure.Accounts;

public sealed class AuthSession
{
    public Guid Key { get; set; }

    public Guid UserId { get; set; }

    public DateTime SignedInAtUtc { get; set; }

    public DateTime ExpiresAtUtc { get; set; }

    public byte[] Ticket { get; set; } = [];
}
