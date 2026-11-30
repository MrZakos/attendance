using Attendance.Application.Tenancy;
using Attendance.Domain.Identity;
using Attendance.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Attendance.Infrastructure.Tests;

public sealed class TenantScopedContextTests
{
    private const string UnusedConnectionString = "Server=unused;Database=attendance;ConnectRetryCount=2";

    [Fact]
    public async Task ScopedContextCarriesTheCompanyOfItsRequest()
    {
        await using var services = Services();
        var company = new TenantId(Guid.NewGuid());

        await using var request = services.CreateAsyncScope();
        request.ServiceProvider.GetRequiredService<TenantContext>().Set(company);

        request.ServiceProvider.GetRequiredService<AttendanceDbContext>().TenantId.ShouldBe(company);
    }

    [Fact]
    public async Task PooledContextTakesTheCompanyOfTheNextRequest()
    {
        await using var services = Services();
        var companyA = new TenantId(Guid.NewGuid());
        var companyB = new TenantId(Guid.NewGuid());

        AttendanceDbContext first;
        await using (var request = services.CreateAsyncScope())
        {
            request.ServiceProvider.GetRequiredService<TenantContext>().Set(companyA);
            first = request.ServiceProvider.GetRequiredService<AttendanceDbContext>();
            first.TenantId.ShouldBe(companyA);
        }

        await using var next = services.CreateAsyncScope();
        next.ServiceProvider.GetRequiredService<TenantContext>().Set(companyB);
        var second = next.ServiceProvider.GetRequiredService<AttendanceDbContext>();

        second.ShouldBeSameAs(first);
        second.TenantId.ShouldBe(companyB);
    }

    [Fact]
    public async Task RequestWithoutACompanyGetsNoContext()
    {
        await using var services = Services();
        await using var request = services.CreateAsyncScope();

        Should.Throw<InvalidOperationException>(() => request.ServiceProvider.GetRequiredService<AttendanceDbContext>());
    }

    [Fact]
    public async Task ConnectionsNeverReconnectSilentlyAndReportErrorsInEnglish()
    {
        await using var services = Services();
        await using var context = services.GetRequiredService<TenantDbContextFactory>().CreateFor(new TenantId(Guid.NewGuid()));

        var connection = new SqlConnectionStringBuilder(context.Database.GetConnectionString());

        connection.ConnectRetryCount.ShouldBe(0);
        connection.CurrentLanguage.ShouldBe("us_english");
    }

    private static ServiceProvider Services() =>
        new ServiceCollection().AddPersistence(UnusedConnectionString).BuildServiceProvider(validateScopes: true);
}
