using Attendance.Application.Clocking;
using Attendance.Application.Idempotency;
using Attendance.Application.Messaging;
using Attendance.Application.Shifts;
using Attendance.Domain.Shifts;

namespace Attendance.Application.Corrections.AddShift;

public sealed class AddShiftHandler(CorrectionSteps steps, IShiftScope scope) : ICommandHandler<AddShiftCommand, ShiftEditOutcome>
{
    public const string Action = "shift.added";

    public async Task<ShiftEditOutcome> HandleAsync(AddShiftCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (CorrectionSteps.Reason(command.Reason) is not { } reason)
        {
            return CorrectionSteps.ReasonMissing();
        }

        if (await scope.EmployeeAsync(command.Company, command.Employee, cancellationToken) is not { } owner
            || !await ShiftScope.MayChangeAsync(scope, command.Company, command.Actor, command.ActsAsAdmin, owner, cancellationToken))
        {
            return CorrectionSteps.NotFound();
        }

        var zone = await steps.TimeZoneAsync(command.Company, cancellationToken);
        if (!steps.TryResolve("start", command.Start, zone, command.Actor, out var start, out var startProblem))
        {
            return startProblem;
        }

        if (!steps.TryResolve("end", command.End, zone, command.Actor, out var end, out var endProblem))
        {
            return endProblem;
        }

        var created = Shift.AddManual(steps.NewShiftId(), command.Company, owner.Employee, start, end);
        if (created is not ShiftEdited { Shift: var shift })
        {
            return CorrectionSteps.Refusal(created, "end");
        }

        var request = CorrectionSteps.Request(
            command.Actor,
            command.IdempotencyKey,
            "shift.add",
            CorrectionSteps.Id(command.Employee.Value),
            CorrectionSteps.Canonical(command.Start),
            CorrectionSteps.Canonical(command.End),
            reason);
        if (await steps.ClaimAsync(request) is { } settled)
        {
            return settled;
        }

        var change = new ShiftChange(ClockCodes.Created, shift, zone, ShiftCorrectionKind.Added, null, reason, command.Actor, Action);
        return await steps.RunAsync(
            request,
            () => steps.Edits.UnderEmployeeLockAsync(command.Company, owner.Employee, token => AddAsync(change, request, token), cancellationToken));
    }

    private async Task<ShiftEditOutcome> AddAsync(ShiftChange change, IdempotencyRequest request, CancellationToken cancellationToken)
    {
        if (await steps.AlreadyAnsweredAsync(request, cancellationToken) is { } answered)
        {
            return answered;
        }

        var shift = change.Shift;
        if (await steps.Edits.OverlapsAsync(shift.TenantId, shift.EmployeeId, shift.Start.Moment, shift.End!.Moment, null, cancellationToken))
        {
            return CorrectionSteps.Overlaps();
        }

        steps.Edits.Add(shift);
        return await steps.CommitAsync(request, change);
    }
}
