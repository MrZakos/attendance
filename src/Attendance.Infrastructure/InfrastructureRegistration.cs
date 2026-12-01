using Attendance.Application.Audit;
using Attendance.Application.Clocking;
using Attendance.Application.Teams;
using Attendance.Application.Companies;
using Attendance.Application.Employees;
using Attendance.Infrastructure.Accounts;
using Attendance.Infrastructure.Audit;
using Attendance.Infrastructure.Clocking;
using Attendance.Infrastructure.Teams;
using Attendance.Infrastructure.Companies;
using Attendance.Infrastructure.Employees;
using Attendance.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace Attendance.Infrastructure;

public static class InfrastructureRegistration
{
    public static IdentityBuilder AddInfrastructure(this IServiceCollection services, string connectionString)
    {
        services.AddPersistence(connectionString);
        services.AddSingleton<ICompanyRegistry, CompanyRegistry>();
        services.AddSingleton<IAuditLog, SqlAuditLog>();
        services.AddScoped<IEmployeeRoster, EfEmployeeRoster>();
        services.AddScoped<ITeamDirectory, EfTeamDirectory>();
        services.AddHybridCache();
        services.AddSingleton<IClockSettings, CachedClockSettings>();
        services.AddScoped<IClockingStore, EfClockingStore>();
        services.AddScoped<IAttendanceReads, EfAttendanceReads>();
        return services.AddAccounts(connectionString);
    }
}
