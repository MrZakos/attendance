using Attendance.Application.Shifts;
using Attendance.Domain.Identity;

namespace Attendance.Application.Tests;

internal sealed class FakeShiftViews : IShiftViews
{
    public List<ListedShift> Rows { get; } = [];

    public ShiftAudience? Audience { get; private set; }

    public ShiftFilter? Filter { get; private set; }

    public TeamId? PresenceTeam { get; private set; }

    public Reach Reached { get; set; } = new([], []);

    public Task<IReadOnlyList<ListedShift>> ShiftsAsync(TenantId company, ShiftAudience audience, ShiftFilter filter, CancellationToken cancellationToken)
    {
        Audience = audience;
        Filter = filter;
        return Task.FromResult<IReadOnlyList<ListedShift>>([.. Rows.Take(filter.Take)]);
    }

    public Task<IReadOnlyList<ListedShift>> PresentAsync(TenantId company, ShiftAudience audience, TeamId? team, CancellationToken cancellationToken)
    {
        Audience = audience;
        PresenceTeam = team;
        return Task.FromResult<IReadOnlyList<ListedShift>>(Rows);
    }

    public Task<Reach> ReachAsync(TenantId company, ShiftAudience audience, CancellationToken cancellationToken)
    {
        Audience = audience;
        return Task.FromResult(Reached);
    }
}
