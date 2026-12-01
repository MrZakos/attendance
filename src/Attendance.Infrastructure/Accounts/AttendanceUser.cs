using Microsoft.AspNetCore.Identity;

namespace Attendance.Infrastructure.Accounts;

public sealed class AttendanceUser : IdentityUser<Guid>
{
    public Guid? TenantId { get; set; }

    public string DisplayName { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;
}
