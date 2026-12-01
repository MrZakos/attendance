using Attendance.Application.Audit;
using Attendance.Application.Companies;
using Attendance.Infrastructure.Accounts;
using Attendance.Infrastructure.Audit;
using Attendance.Infrastructure.Companies;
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
        return services.AddAccounts(connectionString);
    }
}
