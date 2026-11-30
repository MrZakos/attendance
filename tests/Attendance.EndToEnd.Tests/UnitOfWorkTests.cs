using System.Security.Cryptography;
using System.Text;
using Attendance.Application.Idempotency;
using Attendance.Application.Persistence;
using Attendance.Domain.Identity;
using Attendance.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using static Attendance.EndToEnd.Tests.Companies;

namespace Attendance.EndToEnd.Tests;

public sealed class UnitOfWorkTests(AppHostFixture fixture)
{
    private static readonly IdempotencyResponse ClockedIn = new(201, """{"shift":"saved"}""");

    [Fact]
    public async Task RepeatedCommitOfASavedRequestIsReportedAsCommitted()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await CreateAsync(fixture, cancellationToken);
        var employee = await HireAsync(fixture, company, cancellationToken);
        var request = NewRequest();
        var shift = OpenShift(company, employee, "2026-11-30T08:00:00+01:00");

        await using (var first = fixture.RequestFor(company))
        {
            (await Store(first).ClaimAsync(request, cancellationToken)).ShouldBeOfType<IdempotencyClaimed>();
            Commit(first).Context.Shifts.Add(shift);
            Store(first).StageCompletion(request, ClockedIn);
            (await Commit(first).UnitOfWork.CommitAsync(cancellationToken)).ShouldBeOfType<Committed>();
        }

        await using var repeated = fixture.RequestFor(company);
        Commit(repeated).Context.Shifts.Add(shift);
        Store(repeated).StageCompletion(request, ClockedIn);

        (await Commit(repeated).UnitOfWork.CommitAsync(cancellationToken)).ShouldBeOfType<Committed>();
    }

    [Fact]
    public async Task ConflictOfAnotherRequestStaysAConflict()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await CreateAsync(fixture, cancellationToken);
        var employee = await HireAsync(fixture, company, cancellationToken);

        await using (var first = fixture.RequestFor(company))
        {
            Commit(first).Context.Shifts.Add(OpenShift(company, employee, "2026-11-30T08:00:00+01:00"));
            (await Commit(first).UnitOfWork.CommitAsync(cancellationToken)).ShouldBeOfType<Committed>();
        }

        var second = NewRequest();
        await using var other = fixture.RequestFor(company);
        (await Store(other).ClaimAsync(second, cancellationToken)).ShouldBeOfType<IdempotencyClaimed>();
        Commit(other).Context.Shifts.Add(OpenShift(company, employee, "2026-11-30T08:00:07+01:00"));
        Store(other).StageCompletion(second, ClockedIn);

        (await Commit(other).UnitOfWork.CommitAsync(cancellationToken)).ShouldBeOfType<UniqueConflict>().IndexName.ShouldBe("UX_Shifts_OneOpenPerEmployee");
    }

    private static IdempotencyRequest NewRequest() =>
        new(new UserId(Guid.NewGuid()), Guid.NewGuid(), Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("clock-in"))), Guid.NewGuid());

    private static IIdempotencyStore Store(AsyncServiceScope request) => request.ServiceProvider.GetRequiredService<IIdempotencyStore>();

    private static (AttendanceDbContext Context, IUnitOfWork UnitOfWork) Commit(AsyncServiceScope request) =>
        (request.ServiceProvider.GetRequiredService<AttendanceDbContext>(), request.ServiceProvider.GetRequiredService<IUnitOfWork>());
}
