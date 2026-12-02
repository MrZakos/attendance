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

        var names = await NamesAsync(accounts, company, corrections, cancellationToken);
        return [.. corrections.Select(correction => Named(correction, names))];
    }

    public static Task<IReadOnlyDictionary<UserId, string>> NamesAsync(
        IAccountDirectory accounts,
        TenantId company,
        IEnumerable<CorrectionView> corrections,
        CancellationToken cancellationToken) =>
        AccountNames.OfAsync(accounts, company, corrections.Select(correction => correction.Actor), cancellationToken);

    public static CorrectionView Named(CorrectionView correction, IReadOnlyDictionary<UserId, string> names)
    {
        ArgumentNullException.ThrowIfNull(correction);
        ArgumentNullException.ThrowIfNull(names);

        return correction with { ActorName = names.TryGetValue(correction.Actor, out var name) ? name : null };
    }
}
