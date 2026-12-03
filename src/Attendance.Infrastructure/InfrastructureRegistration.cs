using Attendance.Application.Audit;
using Attendance.Application.Audit.ListAuditEvents;
using Attendance.Application.Clocking;
using Attendance.Application.Corrections;
using Attendance.Application.Corrections.GetShiftHistory;
using Attendance.Application.Employees.ExportEmployeeData;
using Attendance.Application.Shifts;
using Attendance.Application.Teams;
using Attendance.Application.Companies;
using Attendance.Application.Employees;
using Attendance.Infrastructure.Accounts;
using Attendance.Infrastructure.Audit;
using Attendance.Infrastructure.Clocking;
using Attendance.Infrastructure.Corrections;
using Attendance.Infrastructure.Shifts;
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
        services.AddSingleton<ICompanyDirectory, CompanyDirectory>();
        services.AddSingleton<IAuditLog, SqlAuditLog>();
        services.AddScoped<IEmployeeRoster, EfEmployeeRoster>();
        services.AddScoped<ITeamDirectory, EfTeamDirectory>();
        services.AddHybridCache();
        services.AddSingleton<IClockSettings, CachedClockSettings>();
        services.AddScoped<IClockingStore, EfClockingStore>();
        services.AddScoped<IAttendanceReads, EfAttendanceReads>();
        services.AddScoped<IShiftScope, EfShiftScope>();
        services.AddScoped<IShiftEdits, EfShiftEdits>();
        services.AddScoped<IShiftHistoryReads, EfShiftHistoryReads>();
        services.AddScoped<IEmployeeDataReads, EfEmployeeDataReads>();
        services.AddScoped<IShiftViews, EfShiftViews>();
        services.AddScoped<IAuditReads, EfAuditReads>();
        return services.AddAccounts(connectionString);
    }
}
