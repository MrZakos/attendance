using Attendance.Application.Company;
using Attendance.Application.Company.GetSettings;
using Attendance.Application.Company.UpdateSettings;
using Attendance.Application.Employees.AddEmployee;
using Attendance.Application.Messaging;
using Attendance.Application.Platform;
using Attendance.Application.Platform.AddCompanyAdmin;
using Attendance.Application.Platform.ChangeCompanyStatus;
using Attendance.Application.Platform.CreateCompany;
using Microsoft.Extensions.DependencyInjection;

namespace Attendance.Application;

public static class ApplicationRegistration
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddCommandHandler<CreateCompanyCommand, PlatformResult, CreateCompanyHandler>();
        services.AddCommandHandler<AddCompanyAdminCommand, PlatformResult, AddCompanyAdminHandler>();
        services.AddCommandHandler<ChangeCompanyStatusCommand, PlatformResult, ChangeCompanyStatusHandler>();
        services.AddQueryHandler<GetCompanySettingsQuery, CompanySettingsView?, GetCompanySettingsHandler>();
        services.AddCommandHandler<UpdateCompanySettingsCommand, UpdateSettingsResult, UpdateCompanySettingsHandler>();
        services.AddCommandHandler<AddEmployeeCommand, AddEmployeeResult, AddEmployeeHandler>();
        return services;
    }
}
