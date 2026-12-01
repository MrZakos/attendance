using System.Net;
using Attendance.Domain.Accounts;
using Attendance.Infrastructure.Accounts;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace Attendance.EndToEnd.Tests;

public sealed class ActivationTests(AppHostFixture fixture)
{
    private const string TooCommon = "1qaz2wsx3edc";

    [Fact]
    public async Task WrongUnknownAndUsedCodesAllGiveTheSameAnswer()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var employee = await People.EmployeeAsync(fixture, company, "eva", cancellationToken);
        using var browser = fixture.NewBrowser();

        var wrong = await AttemptAsync(browser, employee.SignInName, "ABCD-EFGH-JKMN", cancellationToken);
        var unknown = await AttemptAsync(browser, $"ghost@{company.Code}", employee.Code, cancellationToken);
        await browser.ActivateAsync(employee.SignInName, employee.Code, People.Password, cancellationToken);
        var used = await AttemptAsync(browser, employee.SignInName, employee.Code, cancellationToken);

        wrong.ShouldBe((HttpStatusCode.BadRequest, "activation-code-invalid"));
        unknown.ShouldBe(wrong);
        used.ShouldBe(wrong);
    }

    [Fact]
    public async Task WeakPasswordsAreRejectedWithoutUsingTheCode()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var employee = await People.EmployeeAsync(fixture, company, "oliver", cancellationToken);
        using var browser = fixture.NewBrowser();

        using (var common = await browser.PostAsync("/auth/activate", new { signInName = employee.SignInName, code = employee.Code, password = TooCommon }, cancellationToken))
        {
            common.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            (await common.Content.ReadAsStringAsync(cancellationToken)).ShouldContain("PasswordTooCommon");
        }

        using (var withName = await browser.PostAsync("/auth/activate", new { signInName = employee.SignInName, code = employee.Code, password = "oliver-likes-long-walks" }, cancellationToken))
        {
            (await withName.Content.ReadAsStringAsync(cancellationToken)).ShouldContain("PasswordContainsName");
        }

        await browser.ActivateAsync(employee.SignInName, employee.Code, People.Password, cancellationToken);
    }

    [Fact]
    public async Task NewCodeRevokesTheOldOne()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var employee = await People.EmployeeAsync(fixture, company, "sofia", cancellationToken);
        string renewed;
        await using (var scope = fixture.AccountServices.CreateAsyncScope())
        {
            var user = await scope.ServiceProvider.GetRequiredService<UserManager<AttendanceUser>>().FindByNameAsync(employee.SignInName);
            renewed = (await scope.ServiceProvider.GetRequiredService<ActivationCodeService>().IssueAsync(user!, cancellationToken)).Code;
        }

        using var browser = fixture.NewBrowser();
        (await AttemptAsync(browser, employee.SignInName, employee.Code, cancellationToken)).ShouldBe((HttpStatusCode.BadRequest, "activation-code-invalid"));
        await browser.ActivateAsync(employee.SignInName, renewed, People.Password, cancellationToken);
    }

    [Fact]
    public async Task ConfiguredCodeIsIssuedOnlyWhenItChanges()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var employee = await People.EmployeeAsync(fixture, company, "liam", cancellationToken);
        SignInName.TryParse(employee.SignInName, out _).ShouldBeTrue();
        await using var scope = fixture.AccountServices.CreateAsyncScope();
        var codes = scope.ServiceProvider.GetRequiredService<ActivationCodeService>();
        var user = await scope.ServiceProvider.GetRequiredService<UserManager<AttendanceUser>>().FindByNameAsync(employee.SignInName);

        (await codes.EnsureCodeAsync(user!, "CONFIGURED0CODE0ONE0X", cancellationToken)).ShouldBeTrue();
        (await codes.EnsureCodeAsync(user!, "CONFIGURED0CODE0ONE0X", cancellationToken)).ShouldBeFalse();
        (await codes.EnsureCodeAsync(user!, "CONFIGURED0CODE0TWO0X", cancellationToken)).ShouldBeTrue();
    }

    private static async Task<(HttpStatusCode Status, string? Code)> AttemptAsync(
        BrowserClient browser,
        string signInName,
        string code,
        CancellationToken cancellationToken)
    {
        using var response = await browser.PostAsync("/auth/activate", new { signInName, code, password = People.Password }, cancellationToken);
        return (response.StatusCode, await BrowserClient.ProblemCodeAsync(response, cancellationToken));
    }
}
