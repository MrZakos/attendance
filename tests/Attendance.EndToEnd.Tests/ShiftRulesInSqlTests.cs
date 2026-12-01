using Attendance.Application.Persistence;
using Attendance.Domain.Identity;
using Attendance.Domain.Shifts;
using Attendance.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using static Attendance.EndToEnd.Tests.Companies;

namespace Attendance.EndToEnd.Tests;

public sealed class ShiftRulesInSqlTests(AppHostFixture fixture)
{
    private const string OneOpenShiftIndex = "UX_Shifts_OneOpenPerEmployee";

    [Fact]
    public async Task SecondOpenShiftIsAConflictNamedByItsIndex()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await CreateAsync(fixture, cancellationToken);
        var employee = await HireAsync(fixture, company, cancellationToken);

        await using var request = fixture.RequestFor(company);
        var context = request.ServiceProvider.GetRequiredService<AttendanceDbContext>();
        var unitOfWork = request.ServiceProvider.GetRequiredService<IUnitOfWork>();

        context.Shifts.Add(OpenShift(company, employee, "2026-11-30T08:00:00+01:00"));
        (await unitOfWork.CommitAsync(cancellationToken)).ShouldBeOfType<Committed>();
        context.Shifts.Add(OpenShift(company, employee, "2026-11-30T08:00:05+01:00"));

        (await unitOfWork.CommitAsync(cancellationToken)).ShouldBeOfType<UniqueConflict>().IndexName.ShouldBe(OneOpenShiftIndex);
    }

    [Fact]
    public async Task FlaggedAndClosedShiftsLeaveRoomForANewOpenShift()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await CreateAsync(fixture, cancellationToken);
        var employee = await HireAsync(fixture, company, cancellationToken);

        await using var request = fixture.RequestFor(company);
        var context = request.ServiceProvider.GetRequiredService<AttendanceDbContext>();
        var unitOfWork = request.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var forgotten = OpenShift(company, employee, "2026-11-28T08:00:00+01:00");
        context.Shifts.Add(forgotten);
        (await unitOfWork.CommitAsync(cancellationToken)).ShouldBeOfType<Committed>();
        forgotten.FlagIfOpenLongerThan(FourteenHours, At("2026-11-29T08:00:00+01:00")).ShouldBeTrue();
        (await unitOfWork.CommitAsync(cancellationToken)).ShouldBeOfType<Committed>();

        var today = OpenShift(company, employee, "2026-11-30T08:00:00+01:00");
        context.Shifts.Add(today);
        (await unitOfWork.CommitAsync(cancellationToken)).ShouldBeOfType<Committed>();
        today.Close(External("2026-11-30T16:30:00+01:00"), FourteenHours).ShouldBeOfType<ShiftClosed>();
        (await unitOfWork.CommitAsync(cancellationToken)).ShouldBeOfType<Committed>();

        context.Shifts.Add(OpenShift(company, employee, "2026-11-30T17:00:00+01:00"));
        (await unitOfWork.CommitAsync(cancellationToken)).ShouldBeOfType<Committed>();
    }

    [Fact]
    public async Task EndBeforeStartIsRefusedByTheDatabase()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var shift = await ClosedShiftAsync(cancellationToken);

        var failure = await Should.ThrowAsync<SqlException>(() => fixture.ExecuteAsync(
            """
            UPDATE [Shifts]
            SET [EndAt] = DATEADD(hour, -2, [StartAt]), [DurationTicks] = DATEDIFF_BIG(nanosecond, [StartAt], DATEADD(hour, -2, [StartAt])) / 100
            WHERE [Id] = @shift;
            """,
            cancellationToken,
            new SqlParameter("@shift", shift.Id.Value)));

        failure.Number.ShouldBe(AdminSql.ConstraintViolation);
        failure.Message.ShouldContain("CK_Shifts_EndAfterStart");
    }

    [Fact]
    public async Task StoredDurationMustEqualEndMinusStart()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var shift = await ClosedShiftAsync(cancellationToken);

        var failure = await Should.ThrowAsync<SqlException>(() => fixture.ExecuteAsync(
            "UPDATE [Shifts] SET [DurationTicks] = [DurationTicks] + 1 WHERE [Id] = @shift;",
            cancellationToken,
            new SqlParameter("@shift", shift.Id.Value)));

        failure.Number.ShouldBe(AdminSql.ConstraintViolation);
        failure.Message.ShouldContain("CK_Shifts_DurationMatchesTimes");
    }

    [Fact]
    public async Task DurationWithoutAnEndIsRefused()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await CreateAsync(fixture, cancellationToken);
        var employee = await HireAsync(fixture, company, cancellationToken);
        var forgotten = OpenShift(company, employee, "2026-11-28T08:00:00+01:00");
        forgotten.FlagIfOpenLongerThan(FourteenHours, At("2026-11-29T08:00:00+01:00")).ShouldBeTrue();
        await using (var context = fixture.For(company))
        {
            context.Shifts.Add(forgotten);
            await context.SaveChangesAsync(cancellationToken);
        }

        var failure = await Should.ThrowAsync<SqlException>(() => fixture.ExecuteAsync(
            "UPDATE [Shifts] SET [DurationTicks] = 288000000000 WHERE [Id] = @shift;",
            cancellationToken,
            new SqlParameter("@shift", forgotten.Id.Value)));

        failure.Number.ShouldBe(AdminSql.ConstraintViolation);
        failure.Message.ShouldContain("CK_Shifts_DurationMatchesTimes");
    }

    [Fact]
    public async Task AShiftHasOneClockInAndAtMostOneClockOut()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await CreateAsync(fixture, cancellationToken);
        var employee = await HireAsync(fixture, company, cancellationToken);
        var shift = OpenShift(company, employee, "2026-11-30T08:00:00+01:00");

        await using var request = fixture.RequestFor(company);
        var context = request.ServiceProvider.GetRequiredService<AttendanceDbContext>();
        var unitOfWork = request.ServiceProvider.GetRequiredService<IUnitOfWork>();
        context.Shifts.Add(shift);
        context.ClockEvents.Add(Punch(shift, ClockEventKind.In));
        (await unitOfWork.CommitAsync(cancellationToken)).ShouldBeOfType<Committed>();

        context.ClockEvents.Add(Punch(shift, ClockEventKind.In));

        (await unitOfWork.CommitAsync(cancellationToken)).ShouldBeOfType<UniqueConflict>().IndexName.ShouldBe("UX_ClockEvents_OnePunchOfEachKindPerShift");
    }

    private static ClockEvent Punch(Shift shift, ClockEventKind kind) =>
        new(
            new ClockEventId(Guid.NewGuid()),
            shift.TenantId,
            shift.EmployeeId,
            shift.Id,
            kind,
            shift.Start.Moment,
            Zurich,
            TimeNow,
            TimeSpan.FromMilliseconds(180),
            TimeSpan.Zero,
            """{"datetime":"2026-11-30T08:00:00+01:00"}""",
            Guid.NewGuid());

    private async Task<Shift> ClosedShiftAsync(CancellationToken cancellationToken)
    {
        var company = await CreateAsync(fixture, cancellationToken);
        var employee = await HireAsync(fixture, company, cancellationToken);
        var shift = OpenShift(company, employee, "2026-11-30T08:00:00.1234567+01:00");
        shift.Close(External("2026-11-30T16:30:00.7654321+01:00"), FourteenHours).ShouldBeOfType<ShiftClosed>();

        await using var context = fixture.For(company);
        context.Shifts.Add(shift);
        await context.SaveChangesAsync(cancellationToken);
        return shift;
    }
}
