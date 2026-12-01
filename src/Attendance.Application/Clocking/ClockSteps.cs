using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Attendance.Application.Audit;
using Attendance.Application.Identity;
using Attendance.Application.Idempotency;
using Attendance.Application.Persistence;
using Attendance.Application.TimeSources;
using Attendance.Domain.Identity;
using Attendance.Domain.Shifts;

namespace Attendance.Application.Clocking;

public sealed class ClockSteps(
    IIdempotencyStore idempotency,
    IClockSettings settings,
    ITrustedClock clock,
    IAuditLog audit,
    IClockAnswers answers,
    IUnitOfWork unitOfWork,
    IIdGenerator ids,
    TimeProvider time,
    ClockMetrics metrics)
{
    private static readonly TimeSpan RetryShortly = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan RetryTimeSource = TimeSpan.FromSeconds(5);

    public IClockAnswers Answers => answers;

    public async Task<ClockOutcome> CountAsync(string action, Func<Task<ClockOutcome>> decide)
    {
        ArgumentNullException.ThrowIfNull(decide);

        var outcome = ClockCodes.Failed;
        try
        {
            var decided = await decide();
            outcome = decided switch
            {
                ClockAnswered answered => answered.Outcome,
                ClockRejected rejected => rejected.Code,
            };
            return decided;
        }
        finally
        {
            metrics.Record(action, outcome);
        }
    }

    public static bool MayClock(
        [NotNullWhen(true)] ClockingState? state,
        ClockSettings companySettings,
        [NotNullWhen(false)] out ClockRejected? refusal)
    {
        ArgumentNullException.ThrowIfNull(companySettings);

        if (!companySettings.CompanyActive)
        {
            refusal = Forbidden(ClockCodes.CompanySuspended, "This company is suspended.");
            return false;
        }

        if (state is null)
        {
            refusal = Forbidden(ClockCodes.NotAnEmployee, "This account has no employee record.");
            return false;
        }

        if (!state.CanClock)
        {
            refusal = Forbidden(ClockCodes.EmployeeInactive, "This employee is deactivated.");
            return false;
        }

        refusal = null;
        return true;
    }

    public static IdempotencyRequest Request(UserId user, Guid key, string action) =>
        new(user, key, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(action))), Guid.NewGuid());

    public static AuditEntry Entry(UserId user, string action, string entity, object data) =>
        new(AuditActors.User(user), action, entity, JsonSerializer.Serialize(data));

    public async Task<ClockSettings> SettingsAsync(TenantId company, CancellationToken cancellationToken) =>
        await settings.GetAsync(company, cancellationToken)
            ?? throw new InvalidOperationException("The company of the session has no settings.");

    public async Task<ClockOutcome?> ClaimAsync(IdempotencyRequest request) =>
        await idempotency.ClaimAsync(request, CancellationToken.None) switch
        {
            IdempotencyClaimed => null,
            IdempotencyReplay replay => new ClockAnswered(replay.Response, ClockCodes.Replayed),
            IdempotencyInProgress => InProgress(),
            IdempotencyKeyReused => new ClockRejected(ClockCodes.Unprocessable, ClockCodes.IdempotencyKeyReused, "This Idempotency-Key was used for another action.", null),
        };

    public async Task<ClockReading> ReadClockAsync(
        TenantId company,
        ClockSettings companySettings,
        IdempotencyRequest request,
        string action,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(companySettings);
        ArgumentNullException.ThrowIfNull(request);

        var receivedAt = time.GetUtcNow();
        TrustedClockResult result;
        try
        {
            result = await clock.NowAsync(companySettings.TimeZoneId, cancellationToken);
        }
        catch
        {
            await idempotency.ReleaseAsync(request, CancellationToken.None);
            throw;
        }

        if (result is TrustedTime trusted)
        {
            return new ClockReadingTaken(trusted, companySettings);
        }

        await idempotency.ReleaseAsync(request, CancellationToken.None);
        var attempts = result is NoTrustedTime none ? none.Attempts : [];
        await audit.WriteAsync(
            company,
            Entry(request.UserId, "clock.refused", AuditActors.Account(request.UserId), new { Action = action, ReceivedAt = receivedAt, AttendanceTime = false, Attempts = attempts }),
            CancellationToken.None);
        return new ClockReadingRefused(new ClockRejected(
            ClockCodes.Unavailable,
            ClockCodes.TimeSourceUnavailable,
            "No time source answered; try again with the same Idempotency-Key.",
            RetryTimeSource));
    }

    public ClockEvent Punch(Shift shift, ClockEventKind kind, ClockReadingTaken reading, Guid key)
    {
        ArgumentNullException.ThrowIfNull(shift);
        ArgumentNullException.ThrowIfNull(reading);

        var evidence = reading.Time.Evidence;
        return new ClockEvent(
            new ClockEventId(ids.NewId()),
            shift.TenantId,
            shift.EmployeeId,
            shift.Id,
            kind,
            reading.Time.Time.Moment,
            reading.Settings.TimeZoneId,
            evidence.Provider,
            evidence.RoundTrip,
            reading.Time.ServerSkew,
            evidence.RawResponse,
            key);
    }

    public ShiftId NewShiftId() => new(ids.NewId());

    public async Task<ClockOutcome> AnswerAsync(IdempotencyRequest request, IdempotencyResponse answer, string outcome) =>
        await idempotency.CompleteWithoutChangesAsync(request, answer, CancellationToken.None)
            ? new ClockAnswered(answer, outcome)
            : InProgress();

    public async Task<ClockOutcome> RejectAsync(IdempotencyRequest request, ClockRejected rejection)
    {
        await idempotency.ReleaseAsync(request, CancellationToken.None);
        return rejection;
    }

    public async Task<ClockOutcome?> CommitWithoutAnswerAsync(IdempotencyRequest request) =>
        await unitOfWork.CommitAsync(CancellationToken.None) is Committed
            ? null
            : await RejectAsync(request, ConcurrentChange());

    public async Task<ClockOutcome> CommitAsync(
        IdempotencyRequest request,
        IdempotencyResponse answer,
        string outcome,
        IdempotencyResponse? whenAnotherShiftIsOpen)
    {
        idempotency.StageCompletion(request, answer);
        return await unitOfWork.CommitAsync(CancellationToken.None) switch
        {
            Committed => new ClockAnswered(answer, outcome),
            UniqueConflict { IndexName: ClockingConstraints.OneOpenShiftPerEmployee } when whenAnotherShiftIsOpen is not null =>
                await AnswerAsync(request, whenAnotherShiftIsOpen, ClockCodes.AlreadyClockedIn),
            UniqueConflict or ConcurrencyConflict => await RejectAsync(request, ConcurrentChange()),
        };
    }

    private static ClockRejected Forbidden(string code, string title) => new(ClockCodes.Forbidden, code, title, null);

    private static ClockRejected InProgress() =>
        new(ClockCodes.Conflict, ClockCodes.RequestInProgress, "The same request is still running; try again shortly.", RetryShortly);

    private static ClockRejected ConcurrentChange() =>
        new(ClockCodes.Conflict, ClockCodes.ConcurrentChange, "The shift changed at the same moment; try again.", RetryShortly);
}
