using System.Globalization;
using Attendance.Application.Corrections;
using Attendance.Application.Corrections.AddShift;
using Attendance.Application.Corrections.CorrectShift;
using Attendance.Application.Corrections.VoidShift;
using Attendance.Application.Idempotency;
using Attendance.Application.Persistence;
using Attendance.Application.Shifts;
using Attendance.Domain.Identity;
using Attendance.Domain.Shifts;
using Attendance.Domain.Time;
using Microsoft.Extensions.Time.Testing;
using NodaTime.Text;

namespace Attendance.Application.Tests;

public sealed class ShiftCorrectionTests
{
    private const string Reason = "Forgot to clock out";
    private static readonly TenantId Company = new(Guid.NewGuid());
    private static readonly UserId Admin = new(Guid.NewGuid());
    private static readonly UserId Manager = new(Guid.NewGuid());
    private static readonly UserId Worker = new(Guid.NewGuid());
    private static readonly TeamId Kitchen = new(Guid.NewGuid());
    private static readonly EmployeeId WorkerEmployee = new(Guid.NewGuid());
    private static readonly EmployeeId ManagerEmployee = new(Guid.NewGuid());
    private static readonly EmployeeId Outsider = new(Guid.NewGuid());
    private static readonly UserId Former = new(Guid.NewGuid());
    private static readonly EmployeeId FormerEmployee = new(Guid.NewGuid());
    private readonly FakeShiftEdits _edits = new();
    private readonly FakeShiftScope _scope = new();
    private readonly FakeIdempotencyStore _idempotency = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeTimeProvider _time = new(At("2028-01-15T12:00:00+01:00"));
    private readonly CorrectionSteps _steps;

    public ShiftCorrectionTests()
    {
        _scope.Employees[WorkerEmployee] = new ShiftOwner(WorkerEmployee, Worker, Kitchen);
        _scope.Employees[ManagerEmployee] = new ShiftOwner(ManagerEmployee, Manager, null);
        _scope.Employees[Outsider] = new ShiftOwner(Outsider, new UserId(Guid.NewGuid()), new TeamId(Guid.NewGuid()));
        _scope.Employees[FormerEmployee] = new ShiftOwner(FormerEmployee, Former, null);
        _scope.Managed.Add((Manager, Kitchen));
        _steps = new CorrectionSteps(_edits, _idempotency, new FakeClockSettings(), new FakeClockAnswers(), _unitOfWork, new FakeIdGenerator(), _time);
    }

    [Fact]
    public async Task AManagerAddsAManualShiftForTheirTeam()
    {
        var answer = (await AddAsync(Manager, WorkerEmployee, Local("2026-11-30T08:00:00"), Local("2026-11-30T16:30:00"))).ShouldBeOfType<ShiftEditAnswered>().Answer;

        answer.StatusCode.ShouldBe(201);
        var shift = _edits.Shifts.ShouldHaveSingleItem();
        shift.IsManual.ShouldBeTrue();
        shift.Duration.ShouldBe(TimeSpan.FromHours(8.5));
        shift.Start.Origin.ShouldBe($"user:{Manager.Value:N}");
        var correction = _edits.Corrections.ShouldHaveSingleItem();
        correction.Kind.ShouldBe(ShiftCorrectionKind.Added);
        correction.Before.ShouldBeNull();
        correction.Reason.ShouldBe(Reason);
        correction.ActorUserId.ShouldBe(Manager);
        _edits.Audit.ShouldHaveSingleItem().Action.ShouldBe(AddShiftHandler.Action);
        _edits.Locks.ShouldBe([WorkerEmployee]);
        _idempotency.Staged.ShouldBe(answer);
    }

    [Theory]
    [InlineData("2026-03-28T22:00:00", null, "2026-03-29T06:00:00", null, 7)]
    [InlineData("2026-10-24T22:00:00", null, "2026-10-25T06:00:00", null, 9)]
    [InlineData("2026-10-25T02:30:00", "+02:00", "2026-10-25T02:30:00", "+01:00", 1)]
    [InlineData("2027-03-27T22:00:00", null, "2027-03-28T06:00:00", null, 7)]
    [InlineData("2027-10-30T22:00:00", null, "2027-10-31T06:00:00", null, 9)]
    [InlineData("2027-10-31T02:30:00", "+02:00", "2027-10-31T02:30:00", "+01:00", 1)]
    public async Task AManualShiftAcrossAClockChangeCountsRealHours(string start, string? startOffset, string end, string? endOffset, int hours)
    {
        (await AddAsync(Manager, WorkerEmployee, Local(start, startOffset), Local(end, endOffset))).ShouldBeOfType<ShiftEditAnswered>();

        _edits.Shifts.ShouldHaveSingleItem().Duration.ShouldBe(TimeSpan.FromHours(hours));
    }

    [Theory]
    [InlineData("2026-10-25T02:30:00")]
    [InlineData("2027-10-31T02:30:00")]
    public async Task ATimeInTheRepeatedHourNeedsItsOffset(string start)
    {
        var invalid = (await AddAsync(Manager, WorkerEmployee, Local(start), Local("2028-01-01T08:00:00"))).ShouldBeOfType<ShiftEditInvalid>();

        invalid.Field.ShouldBe("start");
        invalid.Code.ShouldBe(CorrectionCodes.OffsetRequired);
        invalid.Offsets.ShouldBe(["+02:00", "+01:00"]);
        _idempotency.Claims.ShouldBe(0);
    }

    [Theory]
    [InlineData("2026-03-29T02:30:00")]
    [InlineData("2027-03-28T02:30:00")]
    public async Task ATimeInTheSkippedHourIsRefused(string end) =>
        (await AddAsync(Manager, WorkerEmployee, Local("2026-03-28T22:00:00"), Local(end))).ShouldBeOfType<ShiftEditInvalid>()
            .ShouldSatisfyAllConditions(
                invalid => invalid.Field.ShouldBe("end"),
                invalid => invalid.Code.ShouldBe(CorrectionCodes.TimeSkipped));

    [Fact]
    public async Task AnOffsetThatDoesNotApplyIsRefused() =>
        (await AddAsync(Manager, WorkerEmployee, Local("2026-07-15T10:00:00", "+01:00"), Local("2026-07-15T12:00:00"))).ShouldBeOfType<ShiftEditInvalid>()
            .Code.ShouldBe(CorrectionCodes.OffsetInvalid);

    [Fact]
    public async Task TimesLaterThanNowAreRefusedBeyondTheClockTolerance()
    {
        (await AddAsync(Manager, WorkerEmployee, Local("2028-01-15T08:00:00"), Local("2028-01-15T12:03:00"))).ShouldBeOfType<ShiftEditInvalid>()
            .Code.ShouldBe(CorrectionCodes.TimeInFuture);
        (await AddAsync(Manager, WorkerEmployee, Local("2028-01-15T08:00:00"), Local("2028-01-15T12:01:00"))).ShouldBeOfType<ShiftEditAnswered>();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData("Two\nlines")]
    public async Task AReasonIsRequired(string? reason)
    {
        var invalid = (await AddAsync(Manager, WorkerEmployee, Local("2026-11-30T08:00:00"), Local("2026-11-30T16:00:00"), reason)).ShouldBeOfType<ShiftEditInvalid>();

        invalid.Field.ShouldBe("reason");
        _edits.Shifts.ShouldBeEmpty();
    }

    [Fact]
    public async Task AManagerCannotTouchAnotherTeam()
    {
        var rejected = (await AddAsync(Manager, Outsider, Local("2026-11-30T08:00:00"), Local("2026-11-30T16:00:00"))).ShouldBeOfType<ShiftEditRejected>();

        rejected.Status.ShouldBe(404);
        rejected.Code.ShouldBe(CorrectionCodes.NotFoundCode);
        _idempotency.Claims.ShouldBe(0);
    }

    [Fact]
    public async Task AManagerMayFixTheirOwnShiftsAndAnAdminAnyone()
    {
        (await AddAsync(Manager, ManagerEmployee, Local("2026-11-30T08:00:00"), Local("2026-11-30T16:00:00"))).ShouldBeOfType<ShiftEditAnswered>();
        (await AddAsync(Admin, Outsider, Local("2026-11-30T08:00:00"), Local("2026-11-30T16:00:00"), admin: true)).ShouldBeOfType<ShiftEditAnswered>();
    }

    [Fact]
    public async Task AnOverlappingShiftIsRefusedAndTheKeyReleased()
    {
        await AddAsync(Manager, WorkerEmployee, Local("2026-11-30T08:00:00"), Local("2026-11-30T16:00:00"));

        var rejected = (await AddAsync(Manager, WorkerEmployee, Local("2026-11-30T15:00:00"), Local("2026-11-30T18:00:00"))).ShouldBeOfType<ShiftEditRejected>();

        rejected.Code.ShouldBe(CorrectionCodes.ShiftOverlaps);
        _idempotency.Released.ShouldBeTrue();
        _edits.Shifts.Count.ShouldBe(1);
    }

    [Fact]
    public async Task AShiftMayStartWhereTheLastOneEnded()
    {
        await AddAsync(Manager, WorkerEmployee, Local("2026-11-30T08:00:00"), Local("2026-11-30T12:00:00"));

        (await AddAsync(Manager, WorkerEmployee, Local("2026-11-30T12:00:00"), Local("2026-11-30T16:00:00"))).ShouldBeOfType<ShiftEditAnswered>();
    }

    [Fact]
    public async Task AnOpenShiftBlocksEverythingAfterItsStart()
    {
        Register(Shift.Open(new ShiftId(Guid.NewGuid()), Company, WorkerEmployee, ClockTime.External(At("2026-11-30T08:00:00+01:00"), "time.now")));

        (await AddAsync(Manager, WorkerEmployee, Local("2026-11-30T20:00:00"), Local("2026-11-30T22:00:00"))).ShouldBeOfType<ShiftEditRejected>()
            .Code.ShouldBe(CorrectionCodes.ShiftOverlaps);
        (await AddAsync(Manager, WorkerEmployee, Local("2026-11-29T20:00:00"), Local("2026-11-29T22:00:00"))).ShouldBeOfType<ShiftEditAnswered>();
    }

    [Fact]
    public async Task AReplayReturnsTheFirstAnswerWithoutALock()
    {
        _idempotency.Claim = new IdempotencyReplay(new IdempotencyResponse(201, "first"));

        (await AddAsync(Manager, WorkerEmployee, Local("2026-11-30T08:00:00"), Local("2026-11-30T16:00:00"))).ShouldBeOfType<ShiftEditAnswered>()
            .Answer.Body.ShouldBe("first");
        _edits.Locks.ShouldBeEmpty();
    }

    [Fact]
    public async Task ACorrectionNeedsTheCurrentVersion()
    {
        var shift = Register(Flagged("2026-11-30T08:00:00+01:00"));

        var rejected = (await CorrectAsync(Manager, shift, null, Local("2026-11-30T17:00:00"), version: "0")).ShouldBeOfType<ShiftEditRejected>();

        rejected.Status.ShouldBe(412);
        rejected.Code.ShouldBe(CorrectionCodes.StaleVersion);
        _idempotency.Released.ShouldBeTrue();
        shift.Status.ShouldBe(ShiftStatus.MissingClockOut);
    }

    [Fact]
    public async Task CorrectingTheEndClosesAFlaggedShiftAndKeepsTheOriginal()
    {
        var shift = Register(Flagged("2026-11-30T08:00:00+01:00"));

        (await CorrectAsync(Manager, shift, null, Local("2026-11-30T17:00:00"), version: "1")).ShouldBeOfType<ShiftEditAnswered>().Answer.StatusCode.ShouldBe(200);

        shift.Status.ShouldBe(ShiftStatus.Closed);
        shift.IsCorrected.ShouldBeTrue();
        var correction = _edits.Corrections.ShouldHaveSingleItem();
        correction.Kind.ShouldBe(ShiftCorrectionKind.Corrected);
        correction.Before!.ShouldContain("\"status\":\"MissingClockOut\"");
        correction.After.ShouldContain("\"status\":\"Closed\"");
        _edits.Audit.ShouldHaveSingleItem().Action.ShouldBe(CorrectShiftHandler.Action);
    }

    [Fact]
    public async Task ACorrectionNeedsANewTime() =>
        (await CorrectAsync(Manager, Register(Flagged("2026-11-30T08:00:00+01:00")), null, null, version: "1")).ShouldBeOfType<ShiftEditInvalid>()
            .Field.ShouldBe("start");

    [Fact]
    public async Task ACorrectedStartThatPassesTheEndIsRefusedOnTheStart()
    {
        var shift = Register(Closed("2026-11-30T08:00:00+01:00", "2026-11-30T12:00:00+01:00"));

        var invalid = (await CorrectAsync(Manager, shift, Local("2026-11-30T13:00:00"), null, version: "1")).ShouldBeOfType<ShiftEditInvalid>();

        invalid.Field.ShouldBe("start");
        invalid.Code.ShouldBe(CorrectionCodes.EndNotAfterStart);
    }

    [Fact]
    public async Task VoidingKeepsTheShiftAndRecordsWhy()
    {
        var shift = Register(Closed("2026-11-30T08:00:00+01:00", "2026-11-30T12:00:00+01:00"));

        (await VoidAsync(Manager, shift)).ShouldBeOfType<ShiftEditAnswered>();

        shift.Status.ShouldBe(ShiftStatus.Voided);
        shift.Duration.ShouldBe(TimeSpan.FromHours(4));
        var correction = _edits.Corrections.ShouldHaveSingleItem();
        correction.Kind.ShouldBe(ShiftCorrectionKind.Voided);
        correction.Reason.ShouldBe(Reason);
        (await VoidAsync(Manager, shift)).ShouldBeOfType<ShiftEditRejected>().Code.ShouldBe(CorrectionCodes.ShiftVoided);
    }

    [Fact]
    public async Task AConcurrentChangeIsAConflictAndReleasesTheKey()
    {
        _unitOfWork.Results.Enqueue(new ConcurrencyConflict());

        var rejected = (await VoidAsync(Manager, Register(Closed("2026-11-30T08:00:00+01:00", "2026-11-30T12:00:00+01:00")))).ShouldBeOfType<ShiftEditRejected>();

        rejected.Code.ShouldBe("concurrent-change");
        _idempotency.Released.ShouldBeTrue();
    }

    [Fact]
    public async Task AnotherTeamsShiftIsNotFound()
    {
        var shift = Register(Closed("2026-11-30T08:00:00+01:00", "2026-11-30T12:00:00+01:00"), Outsider);

        (await VoidAsync(Manager, shift)).ShouldBeOfType<ShiftEditRejected>().Status.ShouldBe(404);
        shift.Status.ShouldBe(ShiftStatus.Closed);
    }

    [Fact]
    public async Task AFlaggedShiftOnlyBlocksAShiftAcrossItsStart()
    {
        Register(Flagged("2026-11-28T08:00:00+01:00"));

        (await AddAsync(Manager, WorkerEmployee, Local("2026-11-28T13:00:00"), Local("2026-11-28T14:00:00"))).ShouldBeOfType<ShiftEditAnswered>();
        (await AddAsync(Manager, WorkerEmployee, Local("2026-11-30T08:00:00"), Local("2026-11-30T12:00:00"))).ShouldBeOfType<ShiftEditAnswered>();
        (await AddAsync(Manager, WorkerEmployee, Local("2026-11-28T07:00:00"), Local("2026-11-28T09:00:00"))).ShouldBeOfType<ShiftEditRejected>()
            .Code.ShouldBe(CorrectionCodes.ShiftOverlaps);
    }

    [Fact]
    public async Task CorrectingTheStartOfAFlaggedShiftIgnoresLaterShifts()
    {
        var flagged = Register(Flagged("2026-11-28T08:00:00+01:00"));
        Register(Closed("2026-11-30T08:00:00+01:00", "2026-11-30T12:00:00+01:00"));

        (await CorrectAsync(Manager, flagged, Local("2026-11-28T07:30:00"), null, version: "1")).ShouldBeOfType<ShiftEditAnswered>();

        flagged.Status.ShouldBe(ShiftStatus.MissingClockOut);
    }

    [Fact]
    public async Task ARetryAfterALostAcknowledgementReplaysTheAddInsteadOfRefusingIt()
    {
        _edits.LoseFirstAcknowledgement = true;

        var answer = (await AddAsync(Manager, WorkerEmployee, Local("2026-11-30T08:00:00"), Local("2026-11-30T12:00:00"))).ShouldBeOfType<ShiftEditAnswered>().Answer;

        answer.StatusCode.ShouldBe(201);
        answer.ShouldBe(_idempotency.Staged);
        _edits.Shifts.ShouldHaveSingleItem();
        _edits.Corrections.ShouldHaveSingleItem();
        _idempotency.Released.ShouldBeFalse();
    }

    [Fact]
    public async Task ARetryAfterALostAcknowledgementReplaysTheCorrectionInsteadOfCallingItStale()
    {
        var shift = Register(Flagged("2026-11-30T08:00:00+01:00"));
        _edits.LoseFirstAcknowledgement = true;

        (await CorrectAsync(Manager, shift, null, Local("2026-11-30T17:00:00"), version: "1")).ShouldBeOfType<ShiftEditAnswered>()
            .Answer.StatusCode.ShouldBe(200);

        shift.Revision.ShouldBe(2);
        _edits.Corrections.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task ARetryAfterALostAcknowledgementReplaysTheVoidInsteadOfCallingItStale()
    {
        var shift = Register(Closed("2026-11-30T08:00:00+01:00", "2026-11-30T12:00:00+01:00"));
        _edits.LoseFirstAcknowledgement = true;

        (await VoidAsync(Manager, shift, version: "1")).ShouldBeOfType<ShiftEditAnswered>().Answer.StatusCode.ShouldBe(200);

        shift.Status.ShouldBe(ShiftStatus.Voided);
        _edits.Corrections.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task AFailureInsideTheLockReleasesTheKey()
    {
        _edits.Failure = new InvalidOperationException("The employee shift lock was not granted.");

        await Should.ThrowAsync<InvalidOperationException>(() => AddAsync(Manager, WorkerEmployee, Local("2026-11-30T08:00:00"), Local("2026-11-30T12:00:00")));

        _idempotency.Released.ShouldBeTrue();
    }

    [Fact]
    public async Task SomeoneWhoNoLongerManagesATeamCannotChangeTheirOwnShifts() =>
        (await AddAsync(Former, FormerEmployee, Local("2026-11-30T08:00:00"), Local("2026-11-30T12:00:00"))).ShouldBeOfType<ShiftEditRejected>()
            .Status.ShouldBe(404);

    [Fact]
    public async Task AVoidNeedsTheCurrentVersion()
    {
        var shift = Register(Closed("2026-11-30T08:00:00+01:00", "2026-11-30T12:00:00+01:00"));

        (await VoidAsync(Manager, shift, version: "0")).ShouldBeOfType<ShiftEditRejected>().Code.ShouldBe(CorrectionCodes.StaleVersion);

        shift.Status.ShouldBe(ShiftStatus.Closed);
    }

    [Fact]
    public void TheRequestHashKeepsItsPartsApart()
    {
        var key = Guid.NewGuid();

        CorrectionSteps.Request(Worker, key, "shift.correct", "a|1", "2").RequestHash
            .ShouldNotBe(CorrectionSteps.Request(Worker, key, "shift.correct", "a", "1|2").RequestHash, StringComparer.Ordinal);
    }

    private static DateTimeOffset At(string value) => DateTimeOffset.Parse(value, CultureInfo.InvariantCulture);

    private static ManualTime Local(string local, string? offset = null) =>
        new(
            LocalDateTimePattern.GeneralIso.Parse(local).Value,
            offset is null ? null : OffsetPattern.CreateWithInvariantCulture("+HH:mm").Parse(offset).Value);

    private static Shift Flagged(string start)
    {
        var shift = Shift.Open(new ShiftId(Guid.NewGuid()), Company, WorkerEmployee, ClockTime.External(At(start), "time.now"));
        shift.FlagMissingClockOut();
        return shift;
    }

    private static Shift Closed(string start, string end)
    {
        var shift = Shift.Open(new ShiftId(Guid.NewGuid()), Company, WorkerEmployee, ClockTime.External(At(start), "time.now"));
        shift.Close(ClockTime.External(At(end), "time.now"), TimeSpan.FromHours(14));
        return shift;
    }

    private Shift Register(Shift shift, EmployeeId? owner = null)
    {
        _edits.Shifts.Add(shift);
        _scope.Owners[shift.Id] = owner ?? shift.EmployeeId;
        return shift;
    }

    private Task<ShiftEditOutcome> AddAsync(UserId actor, EmployeeId employee, ManualTime start, ManualTime end, string? reason = Reason, bool admin = false) =>
        new AddShiftHandler(_steps, _scope).HandleAsync(
            new AddShiftCommand(Company, actor, admin, Guid.NewGuid(), employee, start, end, reason),
            TestContext.Current.CancellationToken);

    private Task<ShiftEditOutcome> CorrectAsync(UserId actor, Shift shift, ManualTime? start, ManualTime? end, string version) =>
        new CorrectShiftHandler(_steps, _scope).HandleAsync(
            new CorrectShiftCommand(Company, actor, false, Guid.NewGuid(), shift.Id, start, end, Reason, version),
            TestContext.Current.CancellationToken);

    private Task<ShiftEditOutcome> VoidAsync(UserId actor, Shift shift, string? version = null) =>
        new VoidShiftHandler(_steps, _scope).HandleAsync(
            new VoidShiftCommand(Company, actor, false, Guid.NewGuid(), shift.Id, Reason, version ?? shift.Revision.ToString(CultureInfo.InvariantCulture)),
            TestContext.Current.CancellationToken);
}
