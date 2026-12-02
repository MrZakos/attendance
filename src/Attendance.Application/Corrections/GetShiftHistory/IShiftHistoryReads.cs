using Attendance.Application.Clocking;
using Attendance.Domain.Identity;

namespace Attendance.Application.Corrections.GetShiftHistory;

public interface IShiftHistoryReads
{
    Task<ShiftView?> ShiftAsync(TenantId company, ShiftId shift, CancellationToken cancellationToken);

    Task<IReadOnlyList<PunchView>> PunchesAsync(TenantId company, ShiftId shift, CancellationToken cancellationToken);

    Task<IReadOnlyList<CorrectionView>> CorrectionsAsync(TenantId company, ShiftId shift, CancellationToken cancellationToken);
}
