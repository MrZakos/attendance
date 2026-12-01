using System.Globalization;
using Attendance.Application.Accounts;
using Attendance.Application.Tenancy;
using Attendance.Domain.Accounts;
using Attendance.Domain.Employees;
using Attendance.Domain.Identity;
using Attendance.Domain.Shifts;
using Attendance.Domain.Tenants;
using Attendance.Domain.Time;
using Attendance.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Attendance.EndToEnd.Tests;

internal static class Companies
{
    public const string Zurich = "Europe/Zurich";
    public const string TimeNow = "time.now";
    public static readonly TimeSpan FourteenHours = TimeSpan.FromHours(14);

    public static async Task<TenantId> CreateAsync(AppHostFixture fixture, CancellationToken cancellationToken)
    {
        var id = new TenantId(Guid.NewGuid());
        await using var context = fixture.AsAdmin();
        context.Tenants.Add(new Tenant(id, $"Company {id.Value:N}", $"c{id.Value:N}"[..30], Zurich, TenantSettings.Default));
        await context.SaveChangesAsync(cancellationToken);
        return id;
    }

    public static async Task<UserId> AccountAsync(AppHostFixture fixture, TenantId tenantId, CancellationToken cancellationToken)
    {
        SignInName.TryCreate($"e{Guid.NewGuid():N}"[..20], $"c{tenantId.Value:N}"[..30], out var name).ShouldBeTrue();
        await using var scope = fixture.AccountServices.CreateAsyncScope();
        var created = await scope.ServiceProvider.GetRequiredService<IAccountDirectory>()
            .CreateAsync(new NewAccount(tenantId, name, "Test Employee", AccountRole.Employee), cancellationToken);
        return created.ShouldBeOfType<AccountCreated>().UserId;
    }

    public static async Task<EmployeeId> HireAsync(AppHostFixture fixture, TenantId tenantId, CancellationToken cancellationToken)
    {
        var user = await AccountAsync(fixture, tenantId, cancellationToken);
        var id = new EmployeeId(Guid.NewGuid());
        await using var context = fixture.For(tenantId);
        context.Employees.Add(new Employee(id, tenantId, user, $"P-{id.Value:N}"));
        await context.SaveChangesAsync(cancellationToken);
        return id;
    }

    public static AttendanceDbContext For(this AppHostFixture fixture, TenantId tenantId) =>
        fixture.AppServices.GetRequiredService<TenantDbContextFactory>().CreateFor(tenantId);

    public static AttendanceDbContext AsAdmin(this AppHostFixture fixture) =>
        fixture.AdminServices.GetRequiredService<TenantDbContextFactory>().CreateFor(default);

    public static AsyncServiceScope RequestFor(this AppHostFixture fixture, TenantId tenantId)
    {
        var scope = fixture.AppServices.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Set(tenantId);
        return scope;
    }

    public static DateTimeOffset At(string isoWithOffset) =>
        DateTimeOffset.Parse(isoWithOffset, CultureInfo.InvariantCulture, DateTimeStyles.None);

    public static ClockTime External(string isoWithOffset) => ClockTime.External(At(isoWithOffset), TimeNow);

    public static Shift OpenShift(TenantId tenantId, EmployeeId employeeId, string clockIn) =>
        Shift.Open(new ShiftId(Guid.NewGuid()), tenantId, employeeId, External(clockIn));
}
