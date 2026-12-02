using Attendance.Application.Shifts;
using Attendance.Domain.Identity;

namespace Attendance.Application.Tests;

internal sealed class FakeShiftScope : IShiftScope
{
    public Dictionary<EmployeeId, ShiftOwner> Employees { get; } = [];

    public Dictionary<ShiftId, EmployeeId> Owners { get; } = [];

    public HashSet<(UserId Manager, TeamId Team)> Managed { get; } = [];

    public Task<ShiftOwner?> EmployeeAsync(TenantId company, EmployeeId employee, CancellationToken cancellationToken) =>
        Task.FromResult(Employees.GetValueOrDefault(employee));

    public Task<ShiftOwner?> ShiftOwnerAsync(TenantId company, ShiftId shift, CancellationToken cancellationToken) =>
        Task.FromResult(Owners.TryGetValue(shift, out var employee) ? Employees.GetValueOrDefault(employee) : null);

    public Task<bool> ManagesAsync(TenantId company, UserId manager, TeamId team, CancellationToken cancellationToken) =>
        Task.FromResult(Managed.Contains((manager, team)));

    public Task<bool> ManagesAnyTeamAsync(TenantId company, UserId manager, CancellationToken cancellationToken) =>
        Task.FromResult(Managed.Any(link => link.Manager == manager));
}
