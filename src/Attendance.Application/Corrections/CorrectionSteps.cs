using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Attendance.Application.Audit;
using Attendance.Application.Clocking;
using Attendance.Application.Idempotency;
using Attendance.Application.Identity;
using Attendance.Application.Persistence;
using Attendance.Domain.Identity;
using Attendance.Domain.Shifts;
using Attendance.Domain.Time;
using NodaTime;
using NodaTime.Text;

namespace Attendance.Application.Corrections;

public sealed class CorrectionSteps(
    IShiftEdits edits,
    IIdempotencyStore idempotency,
    IClockSettings settings,
    IClockAnswers answers,
    IUnitOfWork unitOfWork,
    IIdGenerator ids,
    TimeProvider time)
{
    public static readonly TimeSpan ClockTolerance = TimeSpan.FromMinutes(2);
    private static readonly OffsetPattern OffsetText = OffsetPattern.CreateWithInvariantCulture("+HH:mm");
    private static readonly LocalDateTimePattern LocalText = LocalDateTimePattern.CreateWithInvariantCulture("uuuu'-'MM'-'dd'T'HH':'mm':'ss");
    private static readonly JsonSerializerOptions SnapshotOptions = new(JsonSerializerDefaults.Web);

    public IShiftEdits Edits => edits;

    public static string? Reason(string? reason) => PlainText.Clean(reason, ShiftCorrection.LongestReason);

    public static ShiftEditInvalid ReasonMissing() =>
        new(
            "reason",
            CorrectionCodes.InvalidRequest,
            string.Create(CultureInfo.InvariantCulture, $"Give a reason of at most {ShiftCorrection.LongestReason} characters on one line."),
            []);

    public static ShiftEditRejected NotFound() => new(CorrectionCodes.NotFound, CorrectionCodes.NotFoundCode, "There is no such shift or employee.");

    public static ShiftEditRejected Overlaps() =>
        new(ClockCodes.Conflict, CorrectionCodes.ShiftOverlaps, "Another shift of this person overlaps these times.");

    public static ShiftEditRejected Stale() =>
        new(CorrectionCodes.PreconditionFailed, CorrectionCodes.StaleVersion, "It changed since you read it; read it again.");

    public static IdempotencyRequest Request(UserId actor, Guid key, params string[] parts) =>
        new(actor, key, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(parts)))), Guid.NewGuid());

    public static string Id(Guid id) => id.ToString("N", CultureInfo.InvariantCulture);

    public static DateTimeOffset? ExtentEnd(Shift shift)
    {
        ArgumentNullException.ThrowIfNull(shift);

        return shift.Status switch
        {
            ShiftStatus.Closed => shift.End!.Moment,
            ShiftStatus.MissingClockOut => shift.Start.Moment.AddTicks(1),
            _ => null,
        };
    }

    public static string Canonical(ManualTime? manual) =>
        manual is null ? "-" : LocalText.Format(manual.Local) + (manual.Offset is { } offset ? OffsetText.Format(offset) : string.Empty);

    public static ShiftEditOutcome Refusal(ShiftEditResult result, string field) => result switch
    {
        ShiftEndNotAfterStart => new ShiftEditInvalid(field, CorrectionCodes.EndNotAfterStart, "The end must be after the start.", []),
        ShiftTooLong tooLong => new ShiftEditInvalid(
            field,
            CorrectionCodes.ShiftTooLong,
            string.Create(CultureInfo.InvariantCulture, $"A shift must be shorter than {tooLong.Longest.TotalHours:0} hours."),
            []),
        ShiftAlreadyVoided => new ShiftEditRejected(ClockCodes.Conflict, CorrectionCodes.ShiftVoided, "This shift is voided."),
        ShiftEdited => throw new ArgumentException("An edited shift is not a refusal.", nameof(result)),
    };

    public static string Snapshot(Shift shift)
    {
        ArgumentNullException.ThrowIfNull(shift);

        return JsonSerializer.Serialize(
            new
            {
                Start = shift.Start.Moment,
                StartOrigin = shift.Start.Origin,
                End = shift.End?.Moment,
                EndOrigin = shift.End?.Origin,
                Status = Enum.GetName(shift.Status),
                DurationSeconds = shift.Duration is { } duration ? duration.Ticks / TimeSpan.TicksPerSecond : (long?)null,
                shift.Revision,
            },
            SnapshotOptions);
    }

    public ShiftId NewShiftId() => new(ids.NewId());

    public async Task<string> TimeZoneAsync(TenantId company, CancellationToken cancellationToken) =>
        (await settings.GetAsync(company, cancellationToken) ?? throw new InvalidOperationException("The company of the session has no settings.")).TimeZoneId;

    public bool TryResolve(
        string field,
        ManualTime manual,
        string timeZoneId,
        UserId actor,
        [NotNullWhen(true)] out ClockTime? resolved,
        [NotNullWhen(false)] out ShiftEditInvalid? problem)
    {
        ArgumentNullException.ThrowIfNull(manual);

        var outcome = ManualTimeResolver.Resolve(manual.Local, DateTimeZoneProviders.Tzdb[timeZoneId], manual.Offset);
        if (outcome is ResolvedManualTime { Moment: var moment } && moment <= time.GetUtcNow() + ClockTolerance)
        {
            resolved = ClockTime.Manual(moment, AuditActors.User(actor));
            problem = null;
            return true;
        }

        resolved = null;
        problem = outcome switch
        {
            ResolvedManualTime => new ShiftEditInvalid(field, CorrectionCodes.TimeInFuture, "This time is later than now.", []),
            SkippedLocalTime => new ShiftEditInvalid(field, CorrectionCodes.TimeSkipped, "This local time does not exist: the clocks moved forward then.", []),
            AmbiguousLocalTime ambiguous => new ShiftEditInvalid(
                field,
                CorrectionCodes.OffsetRequired,
                "This local time happened twice; send it with its offset.",
                [OffsetText.Format(ambiguous.EarlierOffset), OffsetText.Format(ambiguous.LaterOffset)]),
            OffsetNotValidForLocalTime => new ShiftEditInvalid(field, CorrectionCodes.OffsetInvalid, "This offset does not apply to this local time.", []),
        };
        return false;
    }

    public async Task<ShiftEditOutcome?> ClaimAsync(IdempotencyRequest request) =>
        await idempotency.ClaimAsync(request, CancellationToken.None) switch
        {
            IdempotencyClaimed => null,
            IdempotencyReplay replay => new ShiftEditAnswered(replay.Response),
            IdempotencyInProgress => new ShiftEditRejected(ClockCodes.Conflict, ClockCodes.RequestInProgress, "The same request is still running; try again shortly."),
            IdempotencyKeyReused => new ShiftEditRejected(ClockCodes.Unprocessable, ClockCodes.IdempotencyKeyReused, "This Idempotency-Key was used for another request."),
        };

    public async Task<ShiftEditOutcome?> AlreadyAnsweredAsync(IdempotencyRequest request, CancellationToken cancellationToken) =>
        await idempotency.CompletedAnswerAsync(request, cancellationToken) is { } answer ? new ShiftEditAnswered(answer) : null;

    public async Task<ShiftEditOutcome> RunAsync(IdempotencyRequest request, Func<Task<ShiftEditOutcome>> run)
    {
        ArgumentNullException.ThrowIfNull(run);

        ShiftEditOutcome outcome;
        try
        {
            outcome = await run();
        }
        catch (Exception failure)
        {
            try
            {
                await idempotency.ReleaseAsync(request, CancellationToken.None);
            }
            catch (Exception releaseFailure)
            {
                throw new AggregateException(failure, releaseFailure);
            }

            throw;
        }

        if (outcome is not ShiftEditAnswered)
        {
            await idempotency.ReleaseAsync(request, CancellationToken.None);
        }

        return outcome;
    }

    public async Task<ShiftEditOutcome> CommitAsync(IdempotencyRequest request, ShiftChange change)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(change);

        var shift = change.Shift;
        var correction = new ShiftCorrectionId(ids.NewId());
        edits.Add(new ShiftCorrection(correction, shift.TenantId, shift.Id, change.Kind, change.Before, Snapshot(shift), change.Reason, change.Actor, time.GetUtcNow()));
        edits.Record(
            shift.TenantId,
            new AuditEntry(
                AuditActors.User(change.Actor),
                change.Action,
                AuditActors.Shift(shift.Id),
                JsonSerializer.Serialize(new { Correction = correction.Value, change.Reason, shift.Revision })));
        var answer = answers.Shift(change.Status, shift, change.TimeZoneId);
        idempotency.StageCompletion(request, answer);
        return await unitOfWork.CommitAsync(CancellationToken.None) is Committed
            ? new ShiftEditAnswered(answer)
            : new ShiftEditRejected(ClockCodes.Conflict, ClockCodes.ConcurrentChange, "The shift changed at the same moment; try again.");
    }
}
