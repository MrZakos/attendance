using System.Diagnostics.Metrics;
using Attendance.Application.Company;
using Attendance.Application.Company.GetSettings;
using Attendance.Application.Company.UpdateSettings;
using Attendance.Application.Messaging;
using Attendance.Domain.Identity;
using Attendance.Domain.Tenants;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;

namespace Attendance.Application.Tests;

public sealed class CompanySettingsHandlerTests
{
    private static readonly UserId Admin = new(Guid.NewGuid());
    private readonly FakeCompanyRegistry _companies = new();
    private readonly FakeAuditLog _audit = new();
    private readonly TenantId _company;

    public CompanySettingsHandlerTests()
    {
        var tenant = new Tenant(new TenantId(Guid.NewGuid()), "Muster AG", "muster", "Europe/Zurich", TenantSettings.Default);
        _companies.Companies[tenant.Id] = tenant;
        _company = tenant.Id;
    }

    [Fact]
    public async Task SettingsAreReadWithTheirVersion()
    {
        var view = await new GetCompanySettingsHandler(_companies)
            .HandleAsync(new GetCompanySettingsQuery(_company), TestContext.Current.CancellationToken);

        view.ShouldBe(new CompanySettingsView(TimeSpan.FromHours(14), 5, false, _companies.CurrentVersion));
    }

    [Fact]
    public async Task PartialChangeKeepsTheOtherSettingsAndIsAudited()
    {
        var result = await Update(_companies.CurrentVersion, requireEmployeeMfa: true);

        var settings = result.ShouldBeOfType<CompanySettingsUpdated>().Settings;
        settings.RequireEmployeeMfa.ShouldBeTrue();
        settings.MissingClockOutLimit.ShouldBe(TimeSpan.FromHours(14));
        settings.Version.ShouldBe(_companies.CurrentVersion);
        var audit = _companies.Audit.ShouldHaveSingleItem();
        audit.Company.ShouldBe(_company);
        audit.Entry.Action.ShouldBe("company.settings-changed");
        audit.Entry.Data.ShouldContain("\"RequireEmployeeMfa\":true");
    }

    [Fact]
    public async Task ALimitInHoursMayHaveDecimals()
    {
        var settings = (await Update(_companies.CurrentVersion, limit: 10.5)).ShouldBeOfType<CompanySettingsUpdated>().Settings;

        settings.MissingClockOutLimit.ShouldBe(TimeSpan.FromMinutes(630));
    }

    [Fact]
    public async Task StaleVersionIsRefusedAndNotAudited()
    {
        (await Update("v-old", requireEmployeeMfa: true)).ShouldBeOfType<CompanySettingsStale>();

        _companies.Audit.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(0.5, null, "missingClockOutLimitHours")]
    [InlineData(25.0, null, "missingClockOutLimitHours")]
    [InlineData(1e20, null, "missingClockOutLimitHours")]
    [InlineData(double.NaN, null, "missingClockOutLimitHours")]
    [InlineData(null, 4, "retentionYears")]
    [InlineData(null, 31, "retentionYears")]
    public async Task OutOfRangeValuesAreRejected(double? hours, int? years, string field) =>
        (await Update(_companies.CurrentVersion, hours, years))
            .ShouldBeOfType<CompanySettingsRejected>().Field.ShouldBe(field);

    [Fact]
    public async Task UnknownCompanyIsMissing()
    {
        var result = await new UpdateCompanySettingsHandler(_companies).HandleAsync(
            new UpdateCompanySettingsCommand(new TenantId(Guid.NewGuid()), "v0", null, null, true, Admin),
            TestContext.Current.CancellationToken);

        result.ShouldBeOfType<CompanySettingsMissing>();
    }

    [Fact]
    public async Task RegisteredHandlerRecordsItsOutcome()
    {
        using var meters = new TestMeterFactory();
        var services = new ServiceCollection()
            .AddSingleton<IMeterFactory>(meters)
            .AddSingleton<Companies.ICompanyRegistry>(_companies)
            .AddSingleton<Audit.IAuditLog>(_audit)
            .AddQueryHandler<GetCompanySettingsQuery, CompanySettingsView?, GetCompanySettingsHandler>();
        await using var provider = services.BuildServiceProvider();
        using var durations = new MetricCollector<double>(meters, HandlerTelemetry.SourceName, "attendance.handler.duration");

        await provider.GetRequiredService<IQueryHandler<GetCompanySettingsQuery, CompanySettingsView?>>()
            .HandleAsync(new GetCompanySettingsQuery(_company), TestContext.Current.CancellationToken);

        var measurement = durations.GetMeasurementSnapshot().ShouldHaveSingleItem();
        measurement.Tags["handler"].ShouldBe(nameof(GetCompanySettingsQuery));
        measurement.Tags["outcome"].ShouldBe(nameof(CompanySettingsView));
    }

    private Task<UpdateSettingsResult> Update(string version, double? limit = null, int? years = null, bool? requireEmployeeMfa = null) =>
        new UpdateCompanySettingsHandler(_companies).HandleAsync(
            new UpdateCompanySettingsCommand(_company, version, limit, years, requireEmployeeMfa, Admin),
            TestContext.Current.CancellationToken);
}
