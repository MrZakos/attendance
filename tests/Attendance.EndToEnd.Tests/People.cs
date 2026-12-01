using System.Net;
using System.Text.Json;
using Attendance.Application.Accounts;
using Attendance.Domain.Accounts;
using Attendance.Domain.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace Attendance.EndToEnd.Tests;

internal static class People
{
    public const string Password = "Violet-Lantern-Harbour-48";

    public static async Task<Company> CompanyWithAdminAsync(AppHostFixture fixture, CancellationToken cancellationToken)
    {
        var platform = await fixture.OperatorAsync(cancellationToken);
        var (id, code) = await NewCompanyAsync(platform, cancellationToken);

        var admin = await AddAdminAsync(platform, id, "admin", cancellationToken);
        var browser = fixture.NewBrowser();
        await browser.ActivateAsync(admin.SignInName, admin.Code, Password, cancellationToken);
        (await browser.SignInAsync(admin.SignInName, Password, cancellationToken)).ShouldBe(BrowserClient.EnrolMfa);
        await browser.EnrolAuthenticatorAsync(cancellationToken);
        return new Company(new TenantId(id), code, admin.SignInName, browser);
    }

    public static async Task<(Guid Id, string Code)> NewCompanyAsync(BrowserClient platform, CancellationToken cancellationToken)
    {
        var code = $"m{Guid.NewGuid():N}"[..20];
        using var created = await platform.PostAsync("/api/v1/platform/tenants", new { name = $"Company {code}", code }, cancellationToken);
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync(cancellationToken));
        return ((await created.Content.ReadFromJsonAsync<JsonElement>(cancellationToken)).GetProperty("id").GetGuid(), code);
    }

    public static async Task<IssuedAccount> AddAdminAsync(BrowserClient platform, Guid company, string localName, CancellationToken cancellationToken)
    {
        using var response = await platform.PostAsync(
            $"/api/v1/platform/tenants/{company}/admins",
            new { localName, displayName = "Company Admin" },
            cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(cancellationToken));
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        return new IssuedAccount(body.GetProperty("signInName").GetString()!, body.GetProperty("activationCode").GetString()!);
    }

    public static async Task<IssuedAccount> HiredEmployeeAsync(Company company, string localName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(company);

        using var response = await company.Admin.PostAsync(
            "/api/v1/employees",
            new { personnelNumber = $"P-{Guid.NewGuid():N}"[..14], displayName = "Hired Employee", localName },
            cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(cancellationToken));
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        return new IssuedAccount(body.GetProperty("signInName").GetString()!, body.GetProperty("activationCode").GetString()!);
    }

    public static async Task<ClockingEmployee> ClockingEmployeeAsync(AppHostFixture fixture, Company company, string localName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fixture);

        var hired = await HiredEmployeeAsync(company, localName, cancellationToken);
        var browser = fixture.NewBrowser();
        await browser.ActivateAsync(hired.SignInName, hired.Code, Password, cancellationToken);
        (await browser.SignInAsync(hired.SignInName, Password, cancellationToken)).ShouldBe(BrowserClient.SignedIn);
        return new ClockingEmployee(browser, hired.SignInName);
    }

    public static async Task<IssuedAccount> EmployeeAsync(AppHostFixture fixture, Company company, string localName, CancellationToken cancellationToken)
    {
        SignInName.TryCreate(localName, company.Code, out var name).ShouldBeTrue();
        await using var scope = fixture.AccountServices.CreateAsyncScope();
        var created = await scope.ServiceProvider.GetRequiredService<IAccountDirectory>()
            .CreateAsync(new NewAccount(company.Id, name, "An Employee", AccountRole.Employee), cancellationToken);
        return new IssuedAccount(name.ToString(), created.ShouldBeOfType<AccountCreated>().ActivationCode.Code);
    }

    public static async Task<BrowserClient> ActiveEmployeeAsync(AppHostFixture fixture, Company company, string localName, CancellationToken cancellationToken)
    {
        var account = await EmployeeAsync(fixture, company, localName, cancellationToken);
        var browser = fixture.NewBrowser();
        await browser.ActivateAsync(account.SignInName, account.Code, Password, cancellationToken);
        return browser;
    }

    internal sealed record Company(TenantId Id, string Code, string AdminSignInName, BrowserClient Admin);

    internal sealed record IssuedAccount(string SignInName, string Code);

    internal sealed record ClockingEmployee(BrowserClient Browser, string SignInName);
}
