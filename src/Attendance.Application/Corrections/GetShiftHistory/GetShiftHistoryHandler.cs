using Attendance.Application.Accounts;
using Attendance.Application.Clocking;
using Attendance.Application.Messaging;
using Attendance.Application.Shifts;

namespace Attendance.Application.Corrections.GetShiftHistory;

public sealed class GetShiftHistoryHandler(IShiftScope scope, IShiftHistoryReads reads, IClockSettings settings, IAccountDirectory accounts)
    : IQueryHandler<GetShiftHistoryQuery, ShiftHistoryResult>
{
    public async Task<ShiftHistoryResult> HandleAsync(GetShiftHistoryQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (await scope.ShiftOwnerAsync(query.Company, query.Shift, cancellationToken) is not { } owner
            || !await ShiftScope.MayReadAsync(scope, query.Company, query.Actor, query.ActsAsAdmin, owner, cancellationToken)
            || await reads.ShiftAsync(query.Company, query.Shift, cancellationToken) is not { } shift)
        {
            return new ShiftHistoryNotFound();
        }

        var punches = await reads.PunchesAsync(query.Company, query.Shift, cancellationToken);
        var corrections = await CorrectorNames.NamedAsync(accounts, query.Company, await reads.CorrectionsAsync(query.Company, query.Shift, cancellationToken), cancellationToken);
        var zone = (await settings.GetAsync(query.Company, cancellationToken) ?? throw new InvalidOperationException("The company of the session has no settings.")).TimeZoneId;
        return new ShiftHistoryView(shift, zone, punches, corrections);
    }
}
