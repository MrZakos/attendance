using Attendance.Domain.Identity;

namespace Attendance.Domain.Teams;

public sealed class Team
{
    public const int LongestName = 100;

    public Team(TeamId id, TenantId tenantId, string name)
    {
        Id = id;
        TenantId = tenantId;
        Name = Checked(name);
    }

    public TeamId Id { get; }

    public TenantId TenantId { get; }

    public string Name { get; private set; }

    public void Rename(string name) => Name = Checked(name);

    private static string Checked(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(name.Length, LongestName, nameof(name));
        return name;
    }
}
