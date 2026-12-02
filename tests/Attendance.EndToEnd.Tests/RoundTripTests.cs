using Attendance.Domain.Audit;
using Attendance.Domain.Employees;
using Attendance.Domain.Identity;
using Attendance.Domain.Shifts;
using Attendance.Domain.Tenants;
using Attendance.Domain.Time;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using static Attendance.EndToEnd.Tests.Companies;

namespace Attendance.EndToEnd.Tests;

public sealed class RoundTripTests(AppHostFixture fixture)
{
    [Theory]
    [InlineData("P 0042")]
    [InlineData("--")]
    public async Task TheDatabaseRefusesAPersonnelNumberOutsideTheRule(string personnelNumber)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await CreateAsync(fixture, cancellationToken);
        var employee = new Employee(new EmployeeId(Guid.NewGuid()), company, await AccountAsync(fixture, company, cancellationToken), personnelNumber);
        await using var writer = fixture.For(company);
        writer.Add(employee);

        var refused = await Should.ThrowAsync<DbUpdateException>(() => writer.SaveChangesAsync(cancellationToken));

        refused.InnerException.ShouldBeOfType<SqlException>().Message.ShouldContain("CK_Employees_PersonnelNumber");
    }

    [Fact]
    public async Task TheDatabaseAcceptsEveryAllowedPersonnelNumberCharacter()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await CreateAsync(fixture, cancellationToken);
        var employee = new Employee(new EmployeeId(Guid.NewGuid()), company, await AccountAsync(fixture, company, cancellationToken), "Az09-_./");
        await using var writer = fixture.For(company);
        writer.Add(employee);

        await writer.SaveChangesAsync(cancellationToken);
    }

    [Fact]
    public async Task EveryEntityReadsBackAsItWasSaved()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await CreateAsync(fixture, cancellationToken);
        var employee = new Employee(new EmployeeId(Guid.NewGuid()), company, await AccountAsync(fixture, company, cancellationToken), "P-0042");
        employee.Deactivate();
        var shift = OpenShift(company, employee.Id, "2026-11-30T07:59:58.1234567+01:00");
        shift.Close(ClockTime.Manual(At("2026-11-30T17:01:02.7654321+01:00"), "manager:anna"), FourteenHours).ShouldBeOfType<ShiftClosed>();
        var clockIn = ClockInFor(company, employee.Id, shift);
        var audit = new AuditEvent(
            new AuditEventId(Guid.NewGuid()),
            company,
            At("2026-11-30T17:01:03.5+01:00"),
            "manager:anna",
            "shift.corrected",
            $"Shift/{shift.Id.Value:N}",
            """{"reason":"forgot to clock out"}""",
            "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01");

        await using (var writer = fixture.For(company))
        {
            writer.AddRange(employee, shift, clockIn, audit);
            await writer.SaveChangesAsync(cancellationToken);
        }

        await using var reader = fixture.For(company);
        var storedEmployee = await reader.Employees.SingleAsync(item => item.Id == employee.Id, cancellationToken);
        var storedShift = await reader.Shifts.SingleAsync(item => item.Id == shift.Id, cancellationToken);
        var storedClockIn = await reader.ClockEvents.SingleAsync(item => item.Id == clockIn.Id, cancellationToken);
        var storedAudit = await reader.AuditEvents.SingleAsync(item => item.Id == audit.Id, cancellationToken);
        var storedCompany = await reader.Tenants.SingleAsync(cancellationToken);

        storedCompany.Id.ShouldBe(company);
        storedCompany.TimeZoneId.ShouldBe(Zurich);
        storedCompany.Status.ShouldBe(TenantStatus.Active);
        storedCompany.Settings.ShouldBe(TenantSettings.Default);
        storedEmployee.PersonnelNumber.ShouldBe("P-0042");
        storedEmployee.Status.ShouldBe(EmployeeStatus.Inactive);
        storedEmployee.UserId.ShouldBe(employee.UserId);
        storedShift.Start.ShouldBe(shift.Start);
        storedShift.End.ShouldBe(shift.End);
        storedShift.Status.ShouldBe(ShiftStatus.Closed);
        storedShift.Duration.ShouldBe(shift.Duration);
        storedShift.WorkDate.ShouldBe(new DateOnly(2026, 11, 30));
        storedClockIn.OccurredAt.EqualsExact(clockIn.OccurredAt).ShouldBeTrue();
        storedClockIn.RoundTrip.ShouldBe(clockIn.RoundTrip);
        storedClockIn.ServerSkew.ShouldBe(clockIn.ServerSkew);
        storedClockIn.ProviderResponse.ShouldBe(clockIn.ProviderResponse);
        storedClockIn.IdempotencyKey.ShouldBe(clockIn.IdempotencyKey);
        storedAudit.At.EqualsExact(audit.At).ShouldBeTrue();
        storedAudit.Data.ShouldBe(audit.Data);
        storedAudit.CorrelationId.ShouldBe(audit.CorrelationId);
    }

    [Fact]
    public async Task AutumnHourKeepsOffsetsAndTicksAndSortsByInstant()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await CreateAsync(fixture, cancellationToken);
        var employee = await HireAsync(fixture, company, cancellationToken);
        var firstPass = OpenShift(company, employee, "2026-10-25T02:30:00.1234567+02:00");
        firstPass.Close(External("2026-10-25T02:50:00.1234567+02:00"), FourteenHours).ShouldBeOfType<ShiftClosed>();
        var secondPass = OpenShift(company, employee, "2026-10-25T02:10:00.7654321+01:00");

        await using (var writer = fixture.For(company))
        {
            writer.Shifts.AddRange(secondPass, firstPass);
            await writer.SaveChangesAsync(cancellationToken);
        }

        await using var reader = fixture.For(company);
        var stored = await reader.Shifts.Where(shift => shift.EmployeeId == employee).OrderBy(shift => shift.Start.Moment).ToListAsync(cancellationToken);

        stored.Select(shift => shift.Id).ShouldBe([firstPass.Id, secondPass.Id]);
        stored[0].Start.Moment.EqualsExact(At("2026-10-25T02:30:00.1234567+02:00")).ShouldBeTrue();
        stored[0].End.ShouldNotBeNull().Moment.EqualsExact(At("2026-10-25T02:50:00.1234567+02:00")).ShouldBeTrue();
        stored[0].Duration.ShouldBe(TimeSpan.FromMinutes(20));
        stored[1].Start.Moment.EqualsExact(At("2026-10-25T02:10:00.7654321+01:00")).ShouldBeTrue();
        stored.ShouldAllBe(shift => shift.WorkDate == new DateOnly(2026, 10, 25));
    }

    [Theory]
    [InlineData("2026-10-25T01:30:00+02:00", "2026-10-25T02:30:00+01:00", 2)]
    [InlineData("2026-03-29T01:30:00+01:00", "2026-03-29T03:30:00+02:00", 1)]
    public async Task ShiftAcrossAClockChangeKeepsBothOffsetsAndItsRealLength(string clockIn, string clockOut, int hours)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await CreateAsync(fixture, cancellationToken);
        var employee = await HireAsync(fixture, company, cancellationToken);
        var shift = OpenShift(company, employee, clockIn);
        shift.Close(External(clockOut), FourteenHours).ShouldBeOfType<ShiftClosed>();

        await using (var writer = fixture.For(company))
        {
            writer.Shifts.Add(shift);
            await writer.SaveChangesAsync(cancellationToken);
        }

        await using var reader = fixture.For(company);
        var stored = await reader.Shifts.SingleAsync(item => item.Id == shift.Id, cancellationToken);

        stored.Start.Moment.EqualsExact(At(clockIn)).ShouldBeTrue();
        stored.End.ShouldNotBeNull().Moment.EqualsExact(At(clockOut)).ShouldBeTrue();
        stored.Duration.ShouldBe(TimeSpan.FromHours(hours));
    }

    private static ClockEvent ClockInFor(TenantId company, EmployeeId employee, Shift shift) =>
        new(
            new ClockEventId(Guid.NewGuid()),
            company,
            employee,
            shift.Id,
            ClockEventKind.In,
            shift.Start.Moment,
            Zurich,
            TimeNow,
            TimeSpan.FromTicks(2_314_567),
            TimeSpan.FromTicks(-1_234_567),
            """{"datetime":"2026-11-30T07:59:58.123456+01:00"}""",
            Guid.NewGuid());
}
