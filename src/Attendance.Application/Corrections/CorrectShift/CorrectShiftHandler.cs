using Attendance.Application.Clocking;
using Attendance.Application.Idempotency;
using Attendance.Application.Messaging;
using Attendance.Application.Shifts;
using Attendance.Domain.Shifts;
using Attendance.Domain.Time;

namespace Attendance.Application.Corrections.CorrectShift;

public sealed class CorrectShiftHandler(CorrectionSteps steps, IShiftScope scope) : ICommandHandler<CorrectShiftCommand, ShiftEditOutcome>
{
    public const string Action = "shift.corrected";

    public async Task<ShiftEditOutcome> HandleAsync(CorrectShiftCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (CorrectionSteps.Reason(command.Reason) is not { } reason)
        {
            return CorrectionSteps.ReasonMissing();
        }

        if (command.Start is null && command.End is null)
        {
            return new ShiftEditInvalid("start", CorrectionCodes.InvalidRequest, "Send a new start, a new end or both.", []);
        }

        if (await scope.ShiftOwnerAsync(command.Company, command.Shift, cancellationToken) is not { } owner
            || !await ShiftScope.MayChangeAsync(scope, command.Company, command.Actor, command.ActsAsAdmin, owner, cancellationToken))
        {
            return CorrectionSteps.NotFound();
        }

        var zone = await steps.TimeZoneAsync(command.Company, cancellationToken);
        ClockTime? start = null;
        if (command.Start is { } wantedStart && !steps.TryResolve("start", wantedStart, zone, command.Actor, out start, out var startProblem))
        {
            return startProblem;
        }

        ClockTime? end = null;
        if (command.End is { } wantedEnd && !steps.TryResolve("end", wantedEnd, zone, command.Actor, out end, out var endProblem))
        {
            return endProblem;
        }

        var request = CorrectionSteps.Request(
            command.Actor,
            command.IdempotencyKey,
            "shift.correct",
            CorrectionSteps.Id(command.Shift.Value),
            CorrectionSteps.Canonical(command.Start),
            CorrectionSteps.Canonical(command.End),
            command.ExpectedVersion,
            reason);
        if (await steps.ClaimAsync(request) is { } settled)
        {
            return settled;
        }

        return await steps.RunAsync(
            request,
            () => steps.Edits.UnderEmployeeLockAsync(
                command.Company,
                owner.Employee,
                token => ApplyAsync(command, new ShiftTimes(start, end, zone, reason), request, token),
                cancellationToken));
    }

    private async Task<ShiftEditOutcome> ApplyAsync(CorrectShiftCommand command, ShiftTimes wanted, IdempotencyRequest request, CancellationToken cancellationToken)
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
        var corrected = shift.Correct(wanted.Start, wanted.End);
        if (corrected is not ShiftEdited)
        {
            return CorrectionSteps.Refusal(corrected, wanted.End is null ? "start" : "end");
        }

        if (await steps.Edits.OverlapsAsync(command.Company, shift.EmployeeId, shift.Start.Moment, CorrectionSteps.ExtentEnd(shift), shift.Id, cancellationToken))
        {
            return CorrectionSteps.Overlaps();
        }

        return await steps.CommitAsync(
            request,
            new ShiftChange(ClockCodes.Ok, shift, wanted.TimeZoneId, ShiftCorrectionKind.Corrected, before, wanted.Reason, command.Actor, Action));
    }

    private sealed record ShiftTimes(ClockTime? Start, ClockTime? End, string TimeZoneId, string Reason);
}
