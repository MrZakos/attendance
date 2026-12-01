using Attendance.Application.Audit;
using Attendance.Application.Idempotency;
using Attendance.Application.Messaging;
using Attendance.Domain.Shifts;

namespace Attendance.Application.Clocking.ClockOut;

public sealed class ClockOutHandler(IClockingStore store, ClockSteps steps) : ICommandHandler<ClockOutCommand, ClockOutcome>
{
    public const string Action = "clock-out";

    public async Task<ClockOutcome> HandleAsync(ClockOutCommand command, CancellationToken cancellationToken) =>
        steps.Counted(Action, await DecideAsync(command, cancellationToken));

    private async Task<ClockOutcome> DecideAsync(ClockOutCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var state = await store.ForClockOutAsync(command.Company, command.User, cancellationToken);
        var settings = await steps.SettingsAsync(command.Company, cancellationToken);
        if (!ClockSteps.MayClock(state, settings, out var refusal))
        {
            return refusal;
        }

        var request = ClockSteps.Request(command.User, command.IdempotencyKey, Action);
        if (await steps.ClaimAsync(request) is { } settled)
        {
            return settled;
        }

        if (state.Shift is not { Status: ShiftStatus.Open } shift)
        {
            return state.Shift is { Status: ShiftStatus.MissingClockOut }
                ? await steps.AnswerAsync(request, PastLimit(), ClockCodes.ClockOutPastLimit)
                : await steps.AnswerAsync(request, NotClockedIn(), ClockCodes.NotClockedIn);
        }

        return await steps.ReadClockAsync(command.Company, settings, request, Action, cancellationToken) switch
        {
            ClockReadingRefused refused => refused.Outcome,
            ClockReadingTaken reading => await CloseAsync(command, shift, request, reading),
        };
    }

    private async Task<ClockOutcome> CloseAsync(ClockOutCommand command, Shift shift, IdempotencyRequest request, ClockReadingTaken reading) =>
        shift.Close(reading.Time.Time, reading.Settings.MissingClockOutLimit) switch
        {
            ShiftClosed => await ClosedAsync(command, shift, request, reading),
            ShiftExceededLimit exceeded => await PastLimitAsync(command, shift, request, reading, exceeded),
            ShiftNotOpen => await steps.AnswerAsync(request, NotClockedIn(), ClockCodes.NotClockedIn),
            ClockOutNotAfterClockIn => await steps.RejectAsync(
                request,
                new ClockRejected(ClockCodes.Conflict, ClockCodes.ClockOutBeforeClockIn, "The time source gave a clock-out before the clock-in; try again.", null)),
        };

    private Task<ClockOutcome> ClosedAsync(ClockOutCommand command, Shift shift, IdempotencyRequest request, ClockReadingTaken reading)
    {
        store.Add(steps.Punch(shift, ClockEventKind.Out, reading, request.Key));
        store.Record(command.Company, ClockSteps.Entry(command.User, "clock.out", AuditActors.Shift(shift.Id), new { At = reading.Time.Time.Moment, Source = reading.Time.Time.Origin, shift.Duration }));
        return steps.CommitAsync(request, steps.Answers.Shift(ClockCodes.Ok, shift, reading.Settings.TimeZoneId), ClockCodes.Recorded, null);
    }

    private Task<ClockOutcome> PastLimitAsync(ClockOutCommand command, Shift shift, IdempotencyRequest request, ClockReadingTaken reading, ShiftExceededLimit exceeded)
    {
        store.Record(
            command.Company,
            ClockSteps.Entry(command.User, "clock.out-refused", AuditActors.Shift(shift.Id), new { At = reading.Time.Time.Moment, Source = reading.Time.Time.Origin, exceeded.Elapsed, exceeded.Limit }));
        return steps.CommitAsync(request, PastLimit(), ClockCodes.ClockOutPastLimit, null);
    }

    private IdempotencyResponse NotClockedIn() =>
        steps.Answers.Problem(ClockCodes.Conflict, ClockCodes.NotClockedIn, "There is no open shift to close.");

    private IdempotencyResponse PastLimit() =>
        steps.Answers.Problem(ClockCodes.Conflict, ClockCodes.ClockOutPastLimit, "The shift was open longer than the company limit; ask your manager to correct it.");
}
