using Attendance.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.DependencyInjection;

namespace Attendance.Infrastructure.Accounts;

public sealed class AccountsDesignTimeDbContextFactory : IDesignTimeDbContextFactory<AccountsDbContext>
{
    private const string DesignTimeConnectionString = "Server=design-time;Database=attendance";

    public AccountsDbContext CreateDbContext(string[] args)
    {
        var identityOptions = new ServiceCollection()
            .Configure<IdentityOptions>(AccountsRegistration.ConfigureIdentity)
            .BuildServiceProvider();
        return new AccountsDbContext(new DbContextOptionsBuilder<AccountsDbContext>()
            .UseAttendanceSqlServer(DesignTimeConnectionString, AccountsDbContext.MigrationsHistoryTable)
            .UseApplicationServiceProvider(identityOptions)
            .Options);
    }
}
