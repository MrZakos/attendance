using Attendance.Domain.Audit;
using Attendance.Domain.Identity;
using Attendance.Domain.Shifts;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using static Attendance.EndToEnd.Tests.Companies;

namespace Attendance.EndToEnd.Tests;

public sealed class EvidenceTests(AppHostFixture fixture)
{
    [Fact]
    public async Task ApiLoginCanRecordEvidenceButNeverChangeOrDeleteIt()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await CreateAsync(fixture, cancellationToken);
        var employee = await HireAsync(fixture, company, cancellationToken);
        var shift = OpenShift(company, employee, "2026-11-30T08:00:00.123456+01:00");

        await using var context = fixture.For(company);
        context.Shifts.Add(shift);
        context.ClockEvents.Add(ClockIn(company, employee, shift));
        context.AuditEvents.Add(new AuditEvent(
            new AuditEventId(Guid.NewGuid()),
            company,
            At("2026-11-30T08:00:01+01:00"),
            $"user:{Guid.NewGuid():N}",
            "shift.clocked-in",
            $"Shift/{shift.Id.Value:N}",
            """{"source":"test"}""",
            null));
        await context.SaveChangesAsync(cancellationToken);

        await ShouldBeDeniedAsync(context, "UPDATE [ClockEvents] SET [Provider] = 'forged'", cancellationToken);
        await ShouldBeDeniedAsync(context, "DELETE FROM [ClockEvents]", cancellationToken);
        await ShouldBeDeniedAsync(context, "UPDATE [AuditEvents] SET [Action] = 'forged'", cancellationToken);
        await ShouldBeDeniedAsync(context, "DELETE FROM [AuditEvents]", cancellationToken);
    }

    private static ClockEvent ClockIn(TenantId company, EmployeeId employee, Shift shift) =>
        new(
            new ClockEventId(Guid.NewGuid()),
            company,
            employee,
            shift.Id,
            ClockEventKind.In,
            shift.Start.Moment,
            Zurich,
            TimeNow,
            TimeSpan.FromMilliseconds(231),
            TimeSpan.FromMilliseconds(-850),
            """{"datetime":"2026-11-30T08:00:00.123456+01:00","timezone":"Europe/Zurich"}""",
            Guid.NewGuid());

    private static async Task ShouldBeDeniedAsync(DbContext context, string statement, CancellationToken cancellationToken)
    {
        var failure = await Should.ThrowAsync<SqlException>(() => context.Database.ExecuteSqlRawAsync(statement, cancellationToken));
        failure.Number.ShouldBe(AdminSql.PermissionDenied);
    }
}
