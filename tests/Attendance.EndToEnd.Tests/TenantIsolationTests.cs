using Attendance.Domain.Employees;
using Attendance.Domain.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using static Attendance.EndToEnd.Tests.Companies;

namespace Attendance.EndToEnd.Tests;

public sealed class TenantIsolationTests(AppHostFixture fixture)
{
    [Fact]
    public async Task QueryFilterShowsACompanyOnlyItsOwnEmployees()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var companyA = await CreateAsync(fixture, cancellationToken);
        var companyB = await CreateAsync(fixture, cancellationToken);
        var employeeOfA = await HireAsync(fixture, companyA, cancellationToken);
        await HireAsync(fixture, companyB, cancellationToken);

        await using var context = fixture.For(companyA);
        var visible = await context.Employees.Select(employee => employee.Id).ToListAsync(cancellationToken);

        visible.ShouldBe([employeeOfA]);
    }

    [Fact]
    public async Task RowLevelSecurityHidesOtherCompaniesWithoutTheQueryFilter()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var companyA = await CreateAsync(fixture, cancellationToken);
        var companyB = await CreateAsync(fixture, cancellationToken);
        await HireAsync(fixture, companyA, cancellationToken);
        await HireAsync(fixture, companyB, cancellationToken);

        await using var context = fixture.For(companyA);
        var companies = await context.Employees.IgnoreQueryFilters().Select(employee => employee.TenantId).Distinct().ToListAsync(cancellationToken);
        var rowsOfB = await context.Database
            .SqlQuery<int>($"SELECT COUNT(*) AS [Value] FROM [Employees] WHERE [TenantId] = {companyB.Value}")
            .SingleAsync(cancellationToken);

        companies.ShouldBe([companyA]);
        rowsOfB.ShouldBe(0);
    }

    [Fact]
    public async Task ACompanySeesOnlyItsOwnCompanyRow()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var companyA = await CreateAsync(fixture, cancellationToken);
        await CreateAsync(fixture, cancellationToken);

        await using var context = fixture.For(companyA);
        var visible = await context.Tenants.IgnoreQueryFilters().Select(tenant => tenant.Id).ToListAsync(cancellationToken);

        visible.ShouldBe([companyA]);
    }

    [Fact]
    public async Task SessionCompanyCannotBeChangedOnAnOpenConnection()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var companyA = await CreateAsync(fixture, cancellationToken);
        var companyB = await CreateAsync(fixture, cancellationToken);

        await using var context = fixture.For(companyA);
        await context.Database.OpenConnectionAsync(cancellationToken);
        var failure = await Should.ThrowAsync<SqlException>(() => context.Database.ExecuteSqlAsync(
            $"EXEC sys.sp_set_session_context @key = N'TenantId', @value = {companyB.Value};",
            cancellationToken));

        failure.Message.ShouldContain("read_only");
    }

    [Fact]
    public async Task WithoutACompanyNoRowIsVisible()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await CreateAsync(fixture, cancellationToken);
        await HireAsync(fixture, company, cancellationToken);

        await using var context = fixture.For(default);
        var visible = await context.Employees.IgnoreQueryFilters().CountAsync(cancellationToken);

        visible.ShouldBe(0);
    }

    [Fact]
    public async Task ACompanyCannotWriteRowsForAnotherCompany()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var companyA = await CreateAsync(fixture, cancellationToken);
        var companyB = await CreateAsync(fixture, cancellationToken);

        var accountOfB = await AccountAsync(fixture, companyB, cancellationToken);

        await using var context = fixture.For(companyA);
        context.Employees.Add(new Employee(new EmployeeId(Guid.NewGuid()), companyB, accountOfB, "P-INTRUDER"));
        var failure = await Should.ThrowAsync<DbUpdateException>(() => context.SaveChangesAsync(cancellationToken));

        failure.InnerException.ShouldBeOfType<SqlException>().Number.ShouldBe(AdminSql.BlockPredicateViolation);
    }

    [Fact]
    public async Task ACompanyCannotMoveItsRowsToAnotherCompany()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var companyA = await CreateAsync(fixture, cancellationToken);
        var companyB = await CreateAsync(fixture, cancellationToken);
        var employee = await HireAsync(fixture, companyA, cancellationToken);
        var accountOfB = await AccountAsync(fixture, companyB, cancellationToken);

        await using var context = fixture.For(companyA);
        var failure = await Should.ThrowAsync<SqlException>(() => context.Database.ExecuteSqlAsync(
            $"UPDATE [Employees] SET [TenantId] = {companyB.Value}, [UserId] = {accountOfB.Value} WHERE [Id] = {employee.Value}",
            cancellationToken));

        failure.Number.ShouldBe(AdminSql.BlockPredicateViolation);
    }

    [Fact]
    public async Task AShiftCannotPointAtAnotherCompanysEmployee()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var companyA = await CreateAsync(fixture, cancellationToken);
        var companyB = await CreateAsync(fixture, cancellationToken);
        var employeeOfB = await HireAsync(fixture, companyB, cancellationToken);

        await using var context = fixture.For(companyA);
        context.Shifts.Add(OpenShift(companyA, employeeOfB, "2026-11-30T08:00:00+01:00"));
        var failure = await Should.ThrowAsync<DbUpdateException>(() => context.SaveChangesAsync(cancellationToken));

        failure.InnerException.ShouldBeOfType<SqlException>().Number.ShouldBe(AdminSql.ConstraintViolation);
    }

    [Fact]
    public async Task AnEmptyCompanyIdIsRefusedEvenForTheDatabaseOwner()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await using var context = fixture.AsAdmin();
        context.Employees.Add(new Employee(new EmployeeId(Guid.NewGuid()), default, new UserId(Guid.NewGuid()), "P-NOBODY"));
        var failure = await Should.ThrowAsync<DbUpdateException>(() => context.SaveChangesAsync(cancellationToken));

        var sqlFailure = failure.InnerException.ShouldBeOfType<SqlException>();
        sqlFailure.Number.ShouldBe(AdminSql.ConstraintViolation);
        sqlFailure.Message.ShouldContain("CK_Employees_TenantId");
    }
}
