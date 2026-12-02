using Attendance.Application.Clocking;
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
            || !await ShiftScope.AllowsAsync(scope, command.Company, command.Actor, command.ActsAsAdmin, owner, cancellationToken))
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
            $"shift.add|{command.Employee.Value:N}|{CorrectionSteps.Canonical(command.Start)}|{CorrectionSteps.Canonical(command.End)}|{reason}");
        if (await steps.ClaimAsync(request) is { } settled)
        {
            return settled;
        }

        var outcome = await steps.Edits.UnderEmployeeLockAsync(
            command.Company,
            owner.Employee,
            async token =>
            {
                if (await steps.Edits.OverlapsAsync(command.Company, owner.Employee, start.Moment, end.Moment, null, token))
                {
                    return CorrectionSteps.Overlaps();
                }

                steps.Edits.Add(shift);
                return await steps.CommitAsync(
                    request,
                    new ShiftChange(ClockCodes.Created, shift, zone, ShiftCorrectionKind.Added, null, reason, command.Actor, Action));
            },
            cancellationToken);
        return await steps.FinishAsync(request, outcome);
    }
}
