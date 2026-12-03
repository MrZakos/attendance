using System.Text.Json;
using Attendance.Application.Audit;
using Attendance.Application.Companies;
using Attendance.Application.Messaging;
using Attendance.Domain.Tenants;

namespace Attendance.Application.Company.UpdateSettings;

public sealed class UpdateCompanySettingsHandler(ICompanyRegistry companies)
    : ICommandHandler<UpdateCompanySettingsCommand, UpdateSettingsResult>
{
    public async Task<UpdateSettingsResult> HandleAsync(UpdateCompanySettingsCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (command.MissingClockOutLimitHours is { } hours
            && !(hours >= CompanySettings.ShortestMissingClockOutLimitHours && hours <= CompanySettings.LongestMissingClockOutLimitHours))
        {
            return new CompanySettingsRejected("missingClockOutLimitHours");
        }

        if (command.RetentionYears is { } years && (years < TenantSettings.MinimumRetentionYears || years > CompanySettings.LongestRetentionYears))
        {
            return new CompanySettingsRejected("retentionYears");
        }

        var change = await companies.ChangeAsync(command.Company, command.ExpectedVersion, company =>
        {
            var before = company.Settings;
            company.ChangeSettings(new TenantSettings(
                command.MissingClockOutLimitHours is { } limit ? TimeSpan.FromHours(limit) : company.Settings.MissingClockOutLimit,
                command.RetentionYears ?? company.Settings.RetentionYears,
                command.RequireEmployeeMfa ?? company.Settings.RequireEmployeeMfa));
            return new AuditEntry(
                AuditActors.User(command.Actor),
                "company.settings-changed",
                AuditActors.Company(command.Company),
                JsonSerializer.Serialize(new { Before = Describe(before), After = Describe(company.Settings) }));
        }, cancellationToken);

        return change switch
        {
            CompanyMissing => new CompanySettingsMissing(),
            CompanyChangeStale => new CompanySettingsStale(),
            CompanyChangeSaved saved => new CompanySettingsUpdated(CompanySettings.View(saved.Record)),
        };
    }

    private static object Describe(TenantSettings settings) =>
        new { MissingClockOutLimitHours = settings.MissingClockOutLimit.TotalHours, settings.RetentionYears, settings.RequireEmployeeMfa };
}
