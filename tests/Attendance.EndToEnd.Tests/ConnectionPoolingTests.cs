using Attendance.Domain.Identity;
using Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Attendance.EndToEnd.Tests.Companies;

namespace Attendance.EndToEnd.Tests;

public sealed class ConnectionPoolingTests(AppHostFixture fixture)
{
    [Fact]
    public async Task OnePooledSessionServesEachCompanyOnlyItsOwnRows()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var (companyA, companyB) = await TwoCompaniesWithStaffAsync(cancellationToken);
        await using var services = DedicatedPool();
        var contexts = services.GetRequiredService<TenantDbContextFactory>();

        var readA = await ReadAsync(contexts.CreateFor(companyA), cancellationToken);
        var readB = await ReadAsync(contexts.CreateFor(companyB), cancellationToken);

        readB.Session.Id.ShouldBe(readA.Session.Id);
        readA.Companies.ShouldBe([companyA]);
        readB.Companies.ShouldBe([companyB]);
    }

    [Fact]
    public async Task OnePooledSessionServesEachCompanyOnlyItsOwnRowsWithSynchronousCalls()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var (companyA, companyB) = await TwoCompaniesWithStaffAsync(cancellationToken);
        await using var services = DedicatedPool();
        var contexts = services.GetRequiredService<TenantDbContextFactory>();

        var readA = Read(contexts.CreateFor(companyA));
        var readB = Read(contexts.CreateFor(companyB));

        readB.Session.Id.ShouldBe(readA.Session.Id);
        readA.Companies.ShouldBe([companyA]);
        readB.Companies.ShouldBe([companyB]);
    }

    [Fact]
    public async Task ContextReturnedWithAnOpenConnectionServesTheNextCompanyOnlyItsRows()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var (companyA, companyB) = await TwoCompaniesWithStaffAsync(cancellationToken);
        await using var services = DedicatedPool();
        var contexts = services.GetRequiredService<TenantDbContextFactory>();

        await using (var first = contexts.CreateFor(companyA))
        {
            await first.Database.OpenConnectionAsync(cancellationToken);
            (await CompaniesAsync(first, cancellationToken)).ShouldBe([companyA]);
        }

        var next = await ReadAsync(contexts.CreateFor(companyB), cancellationToken);

        next.Companies.ShouldBe([companyB]);
    }

    [Fact]
    public async Task KilledSessionOnAnOpenConnectionComesBackWithTheSameCompany()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var (companyA, _) = await TwoCompaniesWithStaffAsync(cancellationToken);
        await using var services = DedicatedPool();

        await using var context = services.GetRequiredService<TenantDbContextFactory>().CreateFor(companyA);
        await context.Database.OpenConnectionAsync(cancellationToken);
        var killed = await SessionAsync(context, cancellationToken);
        await fixture.KillSessionAsync(killed, cancellationToken);

        var companies = await CompaniesAsync(context, cancellationToken);

        companies.ShouldBe([companyA]);
        (await SessionAsync(context, cancellationToken)).ShouldNotBe(killed);
    }

    [Fact]
    public async Task KilledPooledSessionComesBackWithTheSameCompany()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var (companyA, _) = await TwoCompaniesWithStaffAsync(cancellationToken);
        await using var services = DedicatedPool();
        var contexts = services.GetRequiredService<TenantDbContextFactory>();

        var killed = (await ReadAsync(contexts.CreateFor(companyA), cancellationToken)).Session;
        await fixture.KillSessionAsync(killed, cancellationToken);

        var afterKill = await ReadAsync(contexts.CreateFor(companyA), cancellationToken);

        afterKill.Companies.ShouldBe([companyA]);
        afterKill.Session.ShouldNotBe(killed);
    }

    private async Task<(TenantId CompanyA, TenantId CompanyB)> TwoCompaniesWithStaffAsync(CancellationToken cancellationToken)
    {
        var companyA = await CreateAsync(fixture, cancellationToken);
        var companyB = await CreateAsync(fixture, cancellationToken);
        await HireAsync(fixture, companyA, cancellationToken);
        await HireAsync(fixture, companyB, cancellationToken);
        return (companyA, companyB);
    }

    private ServiceProvider DedicatedPool() =>
        AppHostFixture.Persistence(fixture.ApiConnectionString($"attendance-tests-{Guid.NewGuid():N}", maxPoolSize: 1));

    private static async Task<PooledRead> ReadAsync(AttendanceDbContext context, CancellationToken cancellationToken)
    {
        await using (context)
        {
            return new PooledRead(await SessionAsync(context, cancellationToken), await CompaniesAsync(context, cancellationToken));
        }
    }

    private static PooledRead Read(AttendanceDbContext context)
    {
        using (context)
        {
            var session = CurrentSession(context).Single();
            var companies = context.Employees.IgnoreQueryFilters().Select(employee => employee.TenantId).Distinct().ToList();
            return new PooledRead(session, companies);
        }
    }

    private static Task<SqlSession> SessionAsync(AttendanceDbContext context, CancellationToken cancellationToken) =>
        CurrentSession(context).SingleAsync(cancellationToken);

    private static IQueryable<SqlSession> CurrentSession(AttendanceDbContext context) =>
        context.Database.SqlQuery<SqlSession>(
            $"SELECT [session_id] AS [Id], [login_time] AS [LoginTime] FROM sys.dm_exec_sessions WHERE [session_id] = @@SPID");

    private static Task<List<TenantId>> CompaniesAsync(AttendanceDbContext context, CancellationToken cancellationToken) =>
        context.Employees.IgnoreQueryFilters().Select(employee => employee.TenantId).Distinct().ToListAsync(cancellationToken);

    private sealed record PooledRead(SqlSession Session, List<TenantId> Companies);
}
