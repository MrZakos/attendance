using Attendance.Application.Accounts;
using Attendance.Domain.Identity;

namespace Attendance.Application.Corrections.GetShiftHistory;

public static class CorrectorNames
{
    public static async Task<IReadOnlyList<CorrectionView>> NamedAsync(
        IAccountDirectory accounts,
        TenantId company,
        IReadOnlyList<CorrectionView> corrections,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(corrections);

        var names = await AccountNames.OfAsync(accounts, company, corrections.Select(correction => correction.Actor), cancellationToken);
        return [.. corrections.Select(correction => correction with { ActorName = names.TryGetValue(correction.Actor, out var name) ? name : null })];
    }
}
