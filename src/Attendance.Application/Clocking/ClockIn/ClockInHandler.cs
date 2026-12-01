using Attendance.Application.Audit;
using Attendance.Application.Idempotency;
using Attendance.Application.Messaging;
using Attendance.Domain.Shifts;

namespace Attendance.Application.Clocking.ClockIn;

public sealed class ClockInHandler(IClockingStore store, ClockSteps steps) : ICommandHandler<ClockInCommand, ClockOutcome>
{
    public const string Action = "clock-in";

    public async Task<ClockOutcome> HandleAsync(ClockInCommand command, CancellationToken cancellationToken) =>
        steps.Counted(Action, await DecideAsync(command, cancellationToken));

    private async Task<ClockOutcome> DecideAsync(ClockInCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var state = await store.ForClockInAsync(command.Company, command.User, cancellationToken);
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

        return await steps.ReadClockAsync(command.Company, settings, request, Action, cancellationToken) switch
        {
            ClockReadingRefused refused => refused.Outcome,
            ClockReadingTaken reading => await OpenAsync(command, state, request, reading),
        };
    }

    private async Task<ClockOutcome> OpenAsync(ClockInCommand command, ClockingState state, IdempotencyRequest request, ClockReadingTaken reading)
    {
        var alreadyIn = steps.Answers.Problem(ClockCodes.Conflict, ClockCodes.AlreadyClockedIn, "You are already clocked in.");
        if (state.Shift is { } open)
        {
            if (!open.FlagIfOpenLongerThan(reading.Settings.MissingClockOutLimit, reading.Time.Time.Moment))
            {
                return await steps.AnswerAsync(request, alreadyIn, ClockCodes.AlreadyClockedIn);
            }

            store.Record(command.Company, ClockSteps.Entry(command.User, "shift.flagged", AuditActors.Shift(open.Id), new { Reason = "missing-clock-out", FlaggedAt = reading.Time.Time.Moment }));
            if (await steps.CommitWithoutAnswerAsync(request) is { } failed)
            {
                return failed;
            }
        }

        var shift = Shift.Open(steps.NewShiftId(), command.Company, state.Employee, reading.Time.Time);
        store.Add(shift);
        store.Add(steps.Punch(shift, ClockEventKind.In, reading, request.Key));
        store.Record(command.Company, ClockSteps.Entry(command.User, "clock.in", AuditActors.Shift(shift.Id), new { At = shift.Start.Moment, Source = shift.Start.Origin }));
        return await steps.CommitAsync(request, steps.Answers.Shift(ClockCodes.Created, shift, reading.Settings.TimeZoneId), ClockCodes.Recorded, alreadyIn);
    }
}
