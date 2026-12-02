using Attendance.Application.Clocking;
using Attendance.Application.Corrections.GetShiftHistory;
using Attendance.Domain.Identity;

namespace Attendance.Application.Tests;

internal sealed class FakeShiftHistoryReads : IShiftHistoryReads
{
    public Dictionary<ShiftId, ShiftView> Shifts { get; } = [];

    public List<PunchView> Punches { get; } = [];

    public List<CorrectionView> Corrections { get; } = [];

    public Task<ShiftView?> ShiftAsync(TenantId company, ShiftId shift, CancellationToken cancellationToken) =>
        Task.FromResult(Shifts.GetValueOrDefault(shift));

    public Task<IReadOnlyList<PunchView>> PunchesAsync(TenantId company, ShiftId shift, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PunchView>>(Punches);

    public Task<IReadOnlyList<CorrectionView>> CorrectionsAsync(TenantId company, ShiftId shift, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<CorrectionView>>(Corrections);
}
