using Attendance.Application.Clocking;
using Attendance.Application.Idempotency;
using Attendance.Application.Messaging;
using Attendance.Application.Shifts;
using Attendance.Domain.Shifts;

namespace Attendance.Application.Corrections.VoidShift;

public sealed class VoidShiftHandler(CorrectionSteps steps, IShiftScope scope) : ICommandHandler<VoidShiftCommand, ShiftEditOutcome>
{
    public const string Action = "shift.voided";

    public async Task<ShiftEditOutcome> HandleAsync(VoidShiftCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (CorrectionSteps.Reason(command.Reason) is not { } reason)
        {
            return CorrectionSteps.ReasonMissing();
        }

        if (await scope.ShiftOwnerAsync(command.Company, command.Shift, cancellationToken) is not { } owner
            || !await ShiftScope.MayChangeAsync(scope, command.Company, command.Actor, command.ActsAsAdmin, owner, cancellationToken))
        {
            return CorrectionSteps.NotFound();
        }

        var zone = await steps.TimeZoneAsync(command.Company, cancellationToken);
        var request = CorrectionSteps.Request(
            command.Actor,
            command.IdempotencyKey,
            "shift.void",
            CorrectionSteps.Id(command.Shift.Value),
            command.ExpectedVersion,
            reason);
        if (await steps.ClaimAsync(request) is { } settled)
        {
            return settled;
        }

        return await steps.RunAsync(
            request,
            () => steps.Edits.UnderEmployeeLockAsync(command.Company, owner.Employee, token => VoidAsync(command, zone, reason, request, token), cancellationToken));
    }

    private async Task<ShiftEditOutcome> VoidAsync(VoidShiftCommand command, string zone, string reason, IdempotencyRequest request, CancellationToken cancellationToken)
    {
        if (await steps.AlreadyAnsweredAsync(request, cancellationToken) is { } answered)
        {
            return answered;
        }

        if (await steps.Edits.ShiftAsync(command.Company, command.Shift, cancellationToken) is not { } shift)
        {
            return CorrectionSteps.NotFound();
        }

        if (!string.Equals(ShiftView.FormatVersion(shift.Revision), command.ExpectedVersion, StringComparison.Ordinal))
        {
            return CorrectionSteps.Stale();
        }

        var before = CorrectionSteps.Snapshot(shift);
        var voided = shift.Void();
        if (voided is not ShiftEdited)
        {
            return CorrectionSteps.Refusal(voided, "reason");
        }

        return await steps.CommitAsync(
            request,
            new ShiftChange(ClockCodes.Ok, shift, zone, ShiftCorrectionKind.Voided, before, reason, command.Actor, Action));
    }
}
