using Attendance.Domain.Identity;

namespace Attendance.Application.Shifts;

public interface IShiftViews
{
    Task<IReadOnlyList<ListedShift>> ShiftsAsync(TenantId company, ShiftAudience audience, ShiftFilter filter, CancellationToken cancellationToken);

    Task<IReadOnlyList<ListedShift>> PresentAsync(TenantId company, ShiftAudience audience, TeamId? team, CancellationToken cancellationToken);
}
