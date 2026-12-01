using System.Globalization;
using Attendance.Application.Clocking;
using Attendance.Application.Clocking.ClockIn;
using Attendance.Application.Clocking.ClockOut;
using Attendance.Application.Idempotency;
using Attendance.Application.Persistence;
using Attendance.Domain.Identity;
using Attendance.Domain.Shifts;
using Attendance.Domain.Time;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;
using Microsoft.Extensions.Time.Testing;

namespace Attendance.Application.Tests;

public sealed class ClockingHandlerTests : IDisposable
{
    private static readonly TenantId Company = new(Guid.NewGuid());
    private static readonly UserId User = new(Guid.NewGuid());
    private static readonly EmployeeId Employee = new(Guid.NewGuid());
    private readonly FakeClockingStore _store = new() { State = new ClockingState(Employee, true, null) };
    private readonly FakeIdempotencyStore _idempotency = new();
    private readonly FakeTrustedClock _clock = new() { Now = At("2026-12-01T08:00:00+01:00") };
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeAuditLog _audit = new();
    private readonly FakeClockSettings _settings = new();
    private readonly TestMeterFactory _meters = new();
    private readonly ClockMetrics _metrics;

    public ClockingHandlerTests() => _metrics = new ClockMetrics(_meters);

    [Fact]
    public async Task ClockInOpensAShiftWithTheProvidersEvidence()
    {
        var answer = (await ClockIn()).ShouldBeOfType<ClockAnswered>().Answer;

        answer.StatusCode.ShouldBe(201);
        var shift = _store.Shifts.ShouldHaveSingleItem();
        shift.Start.Origin.ShouldBe("time.now");
        var punch = _store.Events.ShouldHaveSingleItem();
        punch.Kind.ShouldBe(ClockEventKind.In);
        punch.ServerSkew.ShouldBe(TimeSpan.FromMilliseconds(-40));
        _store.Audit.ShouldHaveSingleItem().Action.ShouldBe("clock.in");
        _idempotency.Staged.ShouldBe(answer);
    }

    [Fact]
    public async Task NoEmployeeRecordIsRefusedBeforeTheKeyIsClaimed()
    {
        _store.State = null;
        _idempotency.Claim = new IdempotencyReplay(new IdempotencyResponse(201, "stored"));

        (await ClockIn()).ShouldBeOfType<ClockRejected>().Code.ShouldBe(ClockCodes.NotAnEmployee);
        _clock.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task DeactivatedEmployeeIsRefused()
    {
        _store.State = new ClockingState(Employee, false, null);

        (await ClockIn()).ShouldBeOfType<ClockRejected>().Code.ShouldBe(ClockCodes.EmployeeInactive);
    }

    [Fact]
    public async Task ARetryReplaysTheStoredAnswerWithoutAskingTheClock()
    {
        var stored = new IdempotencyResponse(201, "stored");
        _idempotency.Claim = new IdempotencyReplay(stored);

        (await ClockIn()).ShouldBeOfType<ClockAnswered>().Answer.ShouldBe(stored);
        _clock.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task KeyStatesAreAnsweredWithoutWriting()
    {
        _idempotency.Claim = new IdempotencyInProgress();
        var running = (await ClockIn()).ShouldBeOfType<ClockRejected>();
        running.Code.ShouldBe(ClockCodes.RequestInProgress);
        running.RetryAfter.ShouldBe(TimeSpan.FromSeconds(1));

        _idempotency.Claim = new IdempotencyKeyReused();
        (await ClockIn()).ShouldBeOfType<ClockRejected>().Status.ShouldBe(422);
        _unitOfWork.Commits.ShouldBe(0);
    }

    [Fact]
    public async Task WithoutATimeSourceTheKeyIsReleasedAndTheAttemptAudited()
    {
        _clock.Now = null;

        var refused = (await ClockIn()).ShouldBeOfType<ClockRejected>();

        refused.Status.ShouldBe(503);
        refused.RetryAfter.ShouldBe(TimeSpan.FromSeconds(5));
        _idempotency.Released.ShouldBeTrue();
        var attempt = _audit.CompanyEntries.ShouldHaveSingleItem().Entry;
        attempt.Action.ShouldBe("clock.refused");
        attempt.Data.ShouldContain("\"AttendanceTime\":false");
        _store.Shifts.ShouldBeEmpty();
    }

    [Fact]
    public async Task AnOpenShiftWithinTheLimitIsAStoredConflict()
    {
        _store.State = new ClockingState(Employee, true, Open("2026-12-01T06:00:00+01:00"));

        var answer = (await ClockIn()).ShouldBeOfType<ClockAnswered>().Answer;

        answer.Body.ShouldBe(ClockCodes.AlreadyClockedIn);
        _idempotency.CompletedWithoutChanges.ShouldBe(answer);
        _store.Shifts.ShouldBeEmpty();
    }

    [Fact]
    public async Task AnOpenShiftPastTheLimitIsFlaggedAndANewOneOpens()
    {
        var forgotten = Open("2026-11-30T08:00:00+01:00");
        _store.State = new ClockingState(Employee, true, forgotten);

        (await ClockIn()).ShouldBeOfType<ClockAnswered>().Answer.StatusCode.ShouldBe(201);

        forgotten.Status.ShouldBe(ShiftStatus.MissingClockOut);
        _store.Shifts.ShouldHaveSingleItem().Status.ShouldBe(ShiftStatus.Open);
        _unitOfWork.Commits.ShouldBe(2);
        _store.Audit.Select(entry => entry.Action).ShouldBe(["shift.flagged", "clock.in"]);
    }

    [Fact]
    public async Task LosingTheRaceToAnotherDeviceIsAStoredConflict()
    {
        _unitOfWork.Results.Enqueue(new UniqueConflict(ClockingConstraints.OneOpenShiftPerEmployee));

        var answer = (await ClockIn()).ShouldBeOfType<ClockAnswered>().Answer;

        answer.Body.ShouldBe(ClockCodes.AlreadyClockedIn);
        _idempotency.CompletedWithoutChanges.ShouldBe(answer);
    }

    [Fact]
    public async Task ClockOutClosesTheShiftWithItsDuration()
    {
        var open = Open("2026-12-01T00:30:00+01:00");
        _store.State = new ClockingState(Employee, true, open);

        (await ClockOut()).ShouldBeOfType<ClockAnswered>().Answer.StatusCode.ShouldBe(200);

        open.Status.ShouldBe(ShiftStatus.Closed);
        open.Duration.ShouldBe(TimeSpan.FromHours(7.5));
        _store.Events.ShouldHaveSingleItem().Kind.ShouldBe(ClockEventKind.Out);
    }

    [Fact]
    public async Task ClockOutPastTheLimitIsRefusedAndLeavesTheShiftFlagged()
    {
        var open = Open("2026-11-30T08:00:00+01:00");
        _store.State = new ClockingState(Employee, true, open);

        var answer = (await ClockOut()).ShouldBeOfType<ClockAnswered>().Answer;

        answer.Body.ShouldBe(ClockCodes.ClockOutPastLimit);
        _idempotency.Staged.ShouldBe(answer);
        open.Status.ShouldBe(ShiftStatus.MissingClockOut);
        _store.Events.ShouldBeEmpty();
        _store.Audit.ShouldHaveSingleItem().Action.ShouldBe("clock.out-refused");
    }

    [Fact]
    public async Task ClockOutWithoutAShiftIsAStoredConflict()
    {
        var answer = (await ClockOut()).ShouldBeOfType<ClockAnswered>().Answer;

        answer.Body.ShouldBe(ClockCodes.NotClockedIn);
        _idempotency.CompletedWithoutChanges.ShouldBe(answer);
        _clock.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task ClockOutOfAFlaggedShiftIsAStoredPastLimitWithoutAskingTheClock()
    {
        var flagged = Open("2026-11-30T08:00:00+01:00");
        flagged.FlagIfOpenLongerThan(TimeSpan.FromHours(14), At("2026-12-01T08:00:00+01:00")).ShouldBeTrue();
        _store.State = new ClockingState(Employee, true, flagged);

        var answer = (await ClockOut()).ShouldBeOfType<ClockAnswered>().Answer;

        answer.Body.ShouldBe(ClockCodes.ClockOutPastLimit);
        _idempotency.CompletedWithoutChanges.ShouldBe(answer);
        _clock.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task SuspendedCompanyIsRefusedBeforeTheKeyIsClaimed()
    {
        _settings.Settings = _settings.Settings with { CompanyActive = false };

        (await ClockIn()).ShouldBeOfType<ClockRejected>().Code.ShouldBe(ClockCodes.CompanySuspended);
        (await ClockOut()).ShouldBeOfType<ClockRejected>().Code.ShouldBe(ClockCodes.CompanySuspended);
        _idempotency.Claims.ShouldBe(0);
        _clock.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task AConflictOnAnotherIndexIsReleasedForARetry()
    {
        _unitOfWork.Results.Enqueue(new UniqueConflict("UX_Something_Else"));

        var rejected = (await ClockIn()).ShouldBeOfType<ClockRejected>();

        rejected.Code.ShouldBe(ClockCodes.ConcurrentChange);
        _idempotency.Released.ShouldBeTrue();
    }

    [Fact]
    public async Task ACancelledClockReadReleasesTheKey()
    {
        _clock.Failure = new OperationCanceledException();

        await Should.ThrowAsync<OperationCanceledException>(ClockIn);

        _idempotency.Released.ShouldBeTrue();
    }

    [Fact]
    public async Task AFailingClockReadReleasesTheKey()
    {
        _clock.Failure = new InvalidOperationException("broken");

        await Should.ThrowAsync<InvalidOperationException>(ClockIn);

        _idempotency.Released.ShouldBeTrue();
    }

    [Fact]
    public async Task AnAnswerThatCouldNotBeStoredAsksForARetry()
    {
        _idempotency.ClaimStillHeld = false;

        var rejected = (await ClockOut()).ShouldBeOfType<ClockRejected>();

        rejected.Code.ShouldBe(ClockCodes.RequestInProgress);
        rejected.RetryAfter.ShouldBe(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task EveryActionIsCountedByOutcome()
    {
        using var actions = new MetricCollector<long>(_meters, ClockMetrics.MeterName, ClockMetrics.ActionsInstrument);

        await ClockIn();
        _idempotency.Claim = new IdempotencyReplay(new IdempotencyResponse(201, "stored"));
        await ClockIn();
        _store.State = null;
        await ClockOut();

        Counted(actions).ShouldBe(["clock-in recorded", "clock-in replayed", $"clock-out {ClockCodes.NotAnEmployee}"]);
    }

    [Fact]
    public async Task ConflictsAreCountedAsTheAnswerActuallyGiven()
    {
        using var actions = new MetricCollector<long>(_meters, ClockMetrics.MeterName, ClockMetrics.ActionsInstrument);

        _unitOfWork.Results.Enqueue(new UniqueConflict(ClockingConstraints.OneOpenShiftPerEmployee));
        await ClockIn();
        _idempotency.ClaimStillHeld = false;
        _unitOfWork.Results.Enqueue(new UniqueConflict(ClockingConstraints.OneOpenShiftPerEmployee));
        await ClockIn();

        Counted(actions).ShouldBe([$"clock-in {ClockCodes.AlreadyClockedIn}", $"clock-in {ClockCodes.RequestInProgress}"]);
    }

    [Fact]
    public async Task AFailureIsCountedAsFailed()
    {
        using var actions = new MetricCollector<long>(_meters, ClockMetrics.MeterName, ClockMetrics.ActionsInstrument);
        _clock.Failure = new InvalidOperationException("broken");

        await Should.ThrowAsync<InvalidOperationException>(ClockIn);

        Counted(actions).ShouldBe([$"clock-in {ClockCodes.Failed}"]);
    }

    private static string[] Counted(MetricCollector<long> actions) =>
        [.. actions.GetMeasurementSnapshot().Select(measurement => $"{measurement.Tags[ClockMetrics.ActionTag]} {measurement.Tags[ClockMetrics.OutcomeTag]}")];

    public void Dispose() => _meters.Dispose();

    private static DateTimeOffset At(string value) => DateTimeOffset.Parse(value, CultureInfo.InvariantCulture);

    private static Shift Open(string clockIn) => Shift.Open(new ShiftId(Guid.NewGuid()), Company, Employee, ClockTime.External(At(clockIn), "time.now"));

    private ClockSteps Steps() => new(
        _idempotency,
        _settings,
        _clock,
        _audit,
        new FakeClockAnswers(),
        _unitOfWork,
        new FakeIdGenerator(),
        new FakeTimeProvider(At("2026-12-01T07:00:05Z")),
        _metrics);

    private Task<ClockOutcome> ClockIn() =>
        new ClockInHandler(_store, Steps()).HandleAsync(new ClockInCommand(Company, User, Guid.NewGuid()), TestContext.Current.CancellationToken);

    private Task<ClockOutcome> ClockOut() =>
        new ClockOutHandler(_store, Steps()).HandleAsync(new ClockOutCommand(Company, User, Guid.NewGuid()), TestContext.Current.CancellationToken);
}
