using Attendance.Application.Audit.ListAuditEvents;
using Attendance.Application.Companies;
using Attendance.Application.Platform.ListCompanies;
using Attendance.Application.Clocking;
using Attendance.Application.Clocking.ClockIn;
using Attendance.Application.Clocking.ClockOut;
using Attendance.Application.Clocking.GetStatus;
using Attendance.Application.Clocking.GetTimesheet;
using Attendance.Application.Corrections;
using Attendance.Application.Corrections.AddShift;
using Attendance.Application.Corrections.CorrectShift;
using Attendance.Application.Corrections.GetShiftHistory;
using Attendance.Application.Corrections.VoidShift;
using Attendance.Application.Shifts.GetPresence;
using Attendance.Application.Shifts.ListPeople;
using Attendance.Application.Shifts.ListShifts;
using Attendance.Application.Company;
using Attendance.Application.Employees;
using Attendance.Application.Employees.DeactivateEmployee;
using Attendance.Application.Employees.EditEmployee;
using Attendance.Application.Employees.ExportEmployeeData;
using Attendance.Application.Employees.GetEmployee;
using Attendance.Application.Employees.ImportEmployees;
using Attendance.Application.Employees.ListEmployees;
using Attendance.Application.Employees.ReactivateEmployee;
using Attendance.Application.Employees.ResetEmployeePassword;
using Attendance.Application.Employees.ResetEmployeeSecondFactor;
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
        services.AddCommandHandler<ExportEmployeeDataCommand, EmployeeDataExportResult, ExportEmployeeDataHandler>();
        services.AddCommandHandler<ImportEmployeesCommand, EmployeeImportResult, ImportEmployeesHandler>();
        services.AddScoped<EmployeeReader>();
        services.AddQueryHandler<ListEmployeesQuery, ListEmployeesResult, ListEmployeesHandler>();
        services.AddQueryHandler<GetEmployeeQuery, EmployeeView?, GetEmployeeHandler>();
        services.AddCommandHandler<EditEmployeeCommand, EmployeeResult, EditEmployeeHandler>();
        services.AddCommandHandler<DeactivateEmployeeCommand, EmployeeResult, DeactivateEmployeeHandler>();
        services.AddCommandHandler<ReactivateEmployeeCommand, EmployeeResult, ReactivateEmployeeHandler>();
        services.AddCommandHandler<ResetEmployeePasswordCommand, EmployeeResult, ResetEmployeePasswordHandler>();
        services.AddCommandHandler<ResetEmployeeSecondFactorCommand, EmployeeResult, ResetEmployeeSecondFactorHandler>();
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
        services.AddScoped<CorrectionSteps>();
        services.AddCommandHandler<AddShiftCommand, ShiftEditOutcome, AddShiftHandler>();
        services.AddCommandHandler<CorrectShiftCommand, ShiftEditOutcome, CorrectShiftHandler>();
        services.AddCommandHandler<VoidShiftCommand, ShiftEditOutcome, VoidShiftHandler>();
        services.AddQueryHandler<GetShiftHistoryQuery, ShiftHistoryResult, GetShiftHistoryHandler>();
        services.AddQueryHandler<ListShiftsQuery, ShiftListResult, ListShiftsHandler>();
        services.AddQueryHandler<GetPresenceQuery, PresenceResult, GetPresenceHandler>();
        services.AddQueryHandler<ListPeopleQuery, PeopleListed, ListPeopleHandler>();
        services.AddQueryHandler<ListAuditEventsQuery, AuditListResult, ListAuditEventsHandler>();
        services.AddQueryHandler<ListCompaniesQuery, IReadOnlyList<CompanyListing>, ListCompaniesHandler>();
        return services;
    }
}
