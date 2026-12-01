using Attendance.Application.Clocking;
using Attendance.Application.Clocking.ClockIn;
using Attendance.Application.Clocking.ClockOut;
using Attendance.Application.Clocking.GetStatus;
using Attendance.Application.Clocking.GetTimesheet;
using Attendance.Application.Company;
using Attendance.Application.Teams;
using Attendance.Application.Teams.CreateTeam;
using Attendance.Application.Teams.ListTeams;
using Attendance.Application.Teams.RenameTeam;
using Attendance.Application.Teams.SetManagers;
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
        services.AddQueryHandler<ListTeamsQuery, IReadOnlyList<TeamView>, ListTeamsHandler>();
        services.AddCommandHandler<CreateTeamCommand, TeamResult, CreateTeamHandler>();
        services.AddCommandHandler<RenameTeamCommand, TeamResult, RenameTeamHandler>();
        services.AddCommandHandler<SetTeamManagersCommand, TeamResult, SetTeamManagersHandler>();
        services.AddSingleton<ClockMetrics>();
        services.AddScoped<ClockSteps>();
        services.AddCommandHandler<ClockInCommand, ClockOutcome, ClockInHandler>();
        services.AddCommandHandler<ClockOutCommand, ClockOutcome, ClockOutHandler>();
        services.AddQueryHandler<GetStatusQuery, StatusResult, GetStatusHandler>();
        services.AddQueryHandler<GetTimesheetQuery, TimesheetResult, GetTimesheetHandler>();
        return services;
    }
}
