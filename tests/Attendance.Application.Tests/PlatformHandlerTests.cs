using Attendance.Application.Accounts;
using Attendance.Application.Platform;
using Attendance.Application.Platform.AddCompanyAdmin;
using Attendance.Application.Platform.ChangeCompanyStatus;
using Attendance.Application.Platform.CreateCompany;
using Attendance.Domain.Accounts;
using Attendance.Domain.Identity;
using Attendance.Domain.Tenants;

namespace Attendance.Application.Tests;

public sealed class PlatformHandlerTests
{
    private static readonly UserId Operator = new(Guid.NewGuid());
    private readonly FakeCompanyRegistry _companies = new();
    private readonly FakeAccountDirectory _accounts = new();
    private readonly FakeAuditLog _audit = new();

    [Fact]
    public async Task CompanyIsCreatedInZurichByDefaultAndAuditedTwice()
    {
        var result = await Create(" Muster AG ", " Muster ", null);

        var company = _companies.Companies[result.ShouldBeOfType<CompanyCreated>().Company];
        company.Name.ShouldBe("Muster AG");
        company.Code.ShouldBe("muster");
        company.TimeZoneId.ShouldBe(CreateCompanyHandler.DefaultTimeZone);
        _companies.Audit.ShouldHaveSingleItem().Entry.Action.ShouldBe("company.created");
        _audit.PlatformEntries.ShouldHaveSingleItem().Action.ShouldBe("company.created");
    }

    [Theory]
    [InlineData("", "muster", null, "name")]
    [InlineData("Muster\nAG", "muster", null, "name")]
    [InlineData("Muster AG", "platform", null, "code")]
    [InlineData("Muster AG", "m", null, "code")]
    [InlineData("Muster AG", "muster", "Europe/Atlantis", "timeZoneId")]
    public async Task InvalidCompanyIsRejectedByField(string name, string code, string? zone, string field) =>
        (await Create(name, code, zone)).ShouldBeOfType<PlatformRequestRejected>().Field.ShouldBe(field);

    [Fact]
    public async Task TakenCodeIsRefused()
    {
        await Create("Muster AG", "muster", null);

        (await Create("Muster GmbH", "muster", null)).ShouldBeOfType<CompanyCodeTaken>();
    }

    [Fact]
    public async Task AdminGetsAnActivationCodeUnderTheCompanyCode()
    {
        var company = await CreatedCompany();

        var added = (await AddAdmin(company, "Anna.Meier")).ShouldBeOfType<CompanyAdminAdded>();

        added.SignInName.ShouldBe("anna.meier@muster");
        added.ActivationCode.Code.ShouldNotBeNullOrWhiteSpace();
        _accounts.PlatformAudit.ShouldHaveSingleItem().Action.ShouldBe("company.admin-added");
        _audit.CompanyEntries.ShouldHaveSingleItem().Entry.Action.ShouldBe("company.admin-added");
    }

    [Fact]
    public async Task CompanyWithAnActivatedAdminGetsNoOtherAdminFromTheOperator()
    {
        var company = await CreatedCompany();
        _accounts.CompaniesWithActivatedAdmin.Add(company);

        (await AddAdmin(company, "anna.meier")).ShouldBeOfType<CompanyHasAdmin>();
    }

    [Fact]
    public async Task UnactivatedAdminGetsANewCodeForTheSameName()
    {
        var company = await CreatedCompany();
        var first = (await AddAdmin(company, "anna.meier")).ShouldBeOfType<CompanyAdminAdded>();

        var second = (await AddAdmin(company, "anna.meier")).ShouldBeOfType<CompanyAdminAdded>();

        second.Admin.ShouldBe(first.Admin);
        second.ActivationCode.ShouldNotBe(first.ActivationCode);
    }

    [Fact]
    public async Task NameOfAnotherAccountIsTaken()
    {
        var company = await CreatedCompany();
        SignInName.TryCreate("anna.meier", "muster", out var name).ShouldBeTrue();
        await _accounts.CreateAsync(new NewAccount(company, name, "Anna Meier", AccountRole.Employee), TestContext.Current.CancellationToken);

        (await AddAdmin(company, "anna.meier")).ShouldBeOfType<SignInNameTaken>();
    }

    [Fact]
    public async Task NewInvitationNamesThePendingOneItCancels()
    {
        var company = await CreatedCompany();
        await AddAdmin(company, "anna.meier");

        (await AddAdmin(company, "beat.keller")).ShouldBeOfType<CompanyAdminAdded>().SignInName.ShouldBe("beat.keller@muster");

        _audit.CompanyEntries.Last().Entry.Data.ShouldContain("anna.meier@muster");
    }

    [Fact]
    public async Task AdminForAnUnknownCompanyIsNotFound() =>
        (await AddAdmin(new TenantId(Guid.NewGuid()), "anna.meier")).ShouldBeOfType<CompanyNotFound>();

    [Fact]
    public async Task InvalidAdminFieldsAreRejected()
    {
        var company = await CreatedCompany();

        (await AddAdmin(company, "anna meier")).ShouldBeOfType<PlatformRequestRejected>().Field.ShouldBe("localName");
        (await AddAdmin(company, "anna.meier", "Anna\nMeier")).ShouldBeOfType<PlatformRequestRejected>().Field.ShouldBe("displayName");
    }

    [Fact]
    public async Task SuspensionIsSavedAndAudited()
    {
        var company = await CreatedCompany();
        var handler = new ChangeCompanyStatusHandler(_companies, _audit);

        var result = await handler.HandleAsync(new ChangeCompanyStatusCommand(company, TenantStatus.Suspended, Operator), TestContext.Current.CancellationToken);

        result.ShouldBeOfType<CompanyStatusChanged>().Status.ShouldBe(TenantStatus.Suspended);
        _companies.Companies[company].IsActive.ShouldBeFalse();
        _companies.Audit.Last().Entry.Action.ShouldBe("company.suspended");
        _audit.PlatformEntries.Last().Action.ShouldBe("company.suspended");
    }

    [Fact]
    public async Task StatusOfAnUnknownCompanyIsNotFound()
    {
        var handler = new ChangeCompanyStatusHandler(_companies, _audit);

        var result = await handler.HandleAsync(new ChangeCompanyStatusCommand(new TenantId(Guid.NewGuid()), TenantStatus.Suspended, Operator), TestContext.Current.CancellationToken);

        result.ShouldBeOfType<CompanyNotFound>();
    }

    private async Task<TenantId> CreatedCompany() => (await Create("Muster AG", "muster", null)).ShouldBeOfType<CompanyCreated>().Company;

    private Task<PlatformResult> Create(string name, string code, string? zone) =>
        new CreateCompanyHandler(_companies, _audit, new FakeIdGenerator())
            .HandleAsync(new CreateCompanyCommand(name, code, zone, Operator), TestContext.Current.CancellationToken);

    private Task<PlatformResult> AddAdmin(TenantId company, string localName, string displayName = "Anna Meier") =>
        new AddCompanyAdminHandler(_companies, _accounts, _audit)
            .HandleAsync(new AddCompanyAdminCommand(company, localName, displayName, Operator), TestContext.Current.CancellationToken);
}
