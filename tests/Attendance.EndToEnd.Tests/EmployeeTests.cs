using System.Net;
using System.Text.Json;
using Attendance.Domain.Employees;
using Attendance.Domain.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using static Attendance.EndToEnd.Tests.Companies;

namespace Attendance.EndToEnd.Tests;

public sealed class EmployeeTests(AppHostFixture fixture)
{
    [Fact]
    public async Task AdminAddsAnEmployeeWhoActivatesAndSignsIn()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);

        using var response = await company.Admin.PostAsync(
            "/api/v1/employees",
            new { personnelNumber = "P-0001", displayName = "Anna Meier", localName = "Anna.Meier" },
            cancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(cancellationToken));
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
        var added = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        var signInName = added.GetProperty("signInName").GetString()!;
        signInName.ShouldBe($"anna.meier@{company.Code}");
        using var employee = fixture.NewBrowser();
        await employee.ActivateAsync(signInName, added.GetProperty("activationCode").GetString()!, People.Password, cancellationToken);
        (await employee.SignInAsync(signInName, People.Password, cancellationToken)).ShouldBe(BrowserClient.SignedIn);
        var session = await employee.SessionAsync(cancellationToken);
        session.GetProperty("roles").EnumerateArray().Any(role => string.Equals(role.GetString(), "Employee", StringComparison.Ordinal)).ShouldBeTrue();
        var linked = await fixture.QueryAsync(
            """
            SELECT COUNT(*) FROM [Employees] e JOIN [AspNetUsers] u ON u.[Id] = e.[UserId] AND u.[TenantId] = e.[TenantId]
            WHERE u.[UserName] = @name AND e.[Id] = @employee;
            """,
            cancellationToken,
            new SqlParameter("@name", signInName),
            new SqlParameter("@employee", added.GetProperty("employeeId").GetGuid()));
        ((int)linked.ShouldHaveSingleItem()[0]).ShouldBe(1);
    }

    [Fact]
    public async Task AHalfDoneAddIsCompletedAndItsOldCodeStopsWorking()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var orphan = await People.EmployeeAsync(fixture, company, "rita", cancellationToken);

        var completed = await People.HiredEmployeeAsync(company, "rita", cancellationToken);

        completed.SignInName.ShouldBe(orphan.SignInName);
        using var browser = fixture.NewBrowser();
        using (var stale = await browser.PostAsync("/auth/activate", new { signInName = orphan.SignInName, code = orphan.Code, password = People.Password }, cancellationToken))
        {
            (await BrowserClient.ProblemCodeAsync(stale, cancellationToken)).ShouldBe("activation-code-invalid");
        }

        await browser.ActivateAsync(completed.SignInName, completed.Code, People.Password, cancellationToken);
    }

    [Fact]
    public async Task TakenPersonnelNumbersAndSignInNamesAreRefused()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        await AddAsync(company, "P-0100", "max", HttpStatusCode.Created, cancellationToken);

        (await AddAsync(company, "P-0100", "moritz", HttpStatusCode.Conflict, cancellationToken)).ShouldBe("personnel-number-taken");
        (await AddAsync(company, "P-0101", "max", HttpStatusCode.Conflict, cancellationToken)).ShouldBe("sign-in-name-taken");

        var accounts = await fixture.QueryAsync(
            "SELECT COUNT(*) FROM [AspNetUsers] WHERE [UserName] = @name;",
            cancellationToken,
            new SqlParameter("@name", $"moritz@{company.Code}"));
        ((int)accounts.ShouldHaveSingleItem()[0]).ShouldBe(0);
    }

    [Fact]
    public async Task ParallelAddsOfOneNameLeaveOneWorkingCode()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);

        var answers = await Task.WhenAll(
            company.Admin.PostAsync("/api/v1/employees", new { personnelNumber = "P-0400", displayName = "Twin One", localName = "twin" }, cancellationToken),
            company.Admin.PostAsync("/api/v1/employees", new { personnelNumber = "P-0401", displayName = "Twin Two", localName = "twin" }, cancellationToken));
        var created = answers.Where(answer => answer.StatusCode == HttpStatusCode.Created).ToList();
        var winner = await created.ShouldHaveSingleItem().Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        answers.Count(answer => answer.StatusCode == HttpStatusCode.Conflict).ShouldBe(1);
        foreach (var answer in answers)
        {
            answer.Dispose();
        }

        using var browser = fixture.NewBrowser();
        await browser.ActivateAsync(winner.GetProperty("signInName").GetString()!, winner.GetProperty("activationCode").GetString()!, People.Password, cancellationToken);
    }

    [Fact]
    public async Task ARepeatedAddGivesANewCodeOnlyWhileTheAccountIsPending()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var lost = await AddAndReadAsync(company, "P-0300", "lena", cancellationToken);

        var repeated = await AddAndReadAsync(company, "P-0300", "lena", cancellationToken);

        repeated.SignInName.ShouldBe(lost.SignInName);
        using var browser = fixture.NewBrowser();
        using (var stale = await browser.PostAsync("/auth/activate", new { signInName = lost.SignInName, code = lost.Code, password = People.Password }, cancellationToken))
        {
            (await BrowserClient.ProblemCodeAsync(stale, cancellationToken)).ShouldBe("activation-code-invalid");
        }

        await browser.ActivateAsync(repeated.SignInName, repeated.Code, People.Password, cancellationToken);
        (await AddAsync(company, "P-0300", "lena", HttpStatusCode.Conflict, cancellationToken)).ShouldBe("personnel-number-taken");
    }

    [Fact]
    public async Task TheAdminsOwnNameIsRefusedAndTheAdminStillSignsIn()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var localName = company.AdminSignInName.Split('@')[0];

        (await AddAsync(company, "P-0500", localName, HttpStatusCode.Conflict, cancellationToken)).ShouldBe("sign-in-name-taken");

        using var browser = fixture.NewBrowser();
        (await browser.SignInAsync(company.AdminSignInName, People.Password, cancellationToken)).ShouldBe(BrowserClient.Authenticator);
    }

    [Fact]
    public async Task MalformedJsonIsAnInvalidRequest()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);

        using var response = await company.Admin.PostRawJsonAsync("/api/v1/employees", "{\"personnelNumber\":", cancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await BrowserClient.ProblemCodeAsync(response, cancellationToken)).ShouldBe("invalid-request");
    }

    [Fact]
    public async Task OnlyCompanyAdminsAddEmployees()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var hired = await People.HiredEmployeeAsync(company, "eva", cancellationToken);
        using var employee = fixture.NewBrowser();
        await employee.ActivateAsync(hired.SignInName, hired.Code, People.Password, cancellationToken);
        await employee.SignInAsync(hired.SignInName, People.Password, cancellationToken);
        using var anonymous = fixture.NewBrowser();
        var request = new { personnelNumber = "P-0200", displayName = "Not Allowed", localName = "intruder" };

        using var asEmployee = await employee.PostAsync("/api/v1/employees", request, cancellationToken);
        using var asNobody = await anonymous.PostAsync("/api/v1/employees", request, cancellationToken);

        asEmployee.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        asNobody.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await BrowserClient.ProblemCodeAsync(asNobody, cancellationToken)).ShouldBe("authentication-required");
    }

    [Fact]
    public async Task AnEmployeeRowMustUseAnAccountOfItsOwnCompany()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var companyA = await CreateAsync(fixture, cancellationToken);
        var companyB = await CreateAsync(fixture, cancellationToken);
        var accountOfB = await AccountAsync(fixture, companyB, cancellationToken);

        await using var owner = fixture.AsAdmin();
        owner.Employees.Add(new Employee(new EmployeeId(Guid.NewGuid()), companyA, accountOfB, "P-CROSS"));
        var failure = await Should.ThrowAsync<DbUpdateException>(() => owner.SaveChangesAsync(cancellationToken));

        var sqlFailure = failure.InnerException.ShouldBeOfType<SqlException>();
        sqlFailure.Number.ShouldBe(AdminSql.ConstraintViolation);
        sqlFailure.Message.ShouldContain("FK_Employees_AspNetUsers_TenantId_UserId");
    }

    private static async Task<People.IssuedAccount> AddAndReadAsync(People.Company company, string personnelNumber, string localName, CancellationToken cancellationToken)
    {
        using var response = await company.Admin.PostAsync("/api/v1/employees", new { personnelNumber, displayName = "Someone", localName }, cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(cancellationToken));
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        return new People.IssuedAccount(body.GetProperty("signInName").GetString()!, body.GetProperty("activationCode").GetString()!);
    }

    private static async Task<string?> AddAsync(People.Company company, string personnelNumber, string localName, HttpStatusCode expected, CancellationToken cancellationToken)
    {
        using var response = await company.Admin.PostAsync(
            "/api/v1/employees",
            new { personnelNumber, displayName = "Someone", localName },
            cancellationToken);
        response.StatusCode.ShouldBe(expected, await response.Content.ReadAsStringAsync(cancellationToken));
        return await BrowserClient.ProblemCodeAsync(response, cancellationToken);
    }
}
