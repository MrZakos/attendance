using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Attendance.Domain.Shifts;
using Microsoft.Data.SqlClient;

namespace Attendance.EndToEnd.Tests;

[Collection(SerialClocking.Name)]
public sealed class EmployeeManagementTests(AppHostFixture fixture)
{
    private const string ChosenAfterReset = "Quartz-Meadow-Lantern-73";

    [Fact]
    public async Task AdminListsEmployeesPageByPageAndByTeam()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var (kitchen, _) = await Teams.CreateAsync(company, "Kitchen", cancellationToken);
        await Employees.AddAsync(company, "P-3", "cara", null, cancellationToken);
        await Employees.AddAsync(company, "P-1", "anna", kitchen, cancellationToken);
        await Employees.AddAsync(company, "P-2", "ben", kitchen, cancellationToken);

        var first = await Employees.ReadAsync(company, $"{Employees.Path}?limit=2", cancellationToken);
        var next = first.GetProperty("next").GetString();
        var second = await Employees.ReadAsync(company, $"{Employees.Path}?limit=2&after={Uri.EscapeDataString(next!)}", cancellationToken);
        var inKitchen = await Employees.ReadAsync(company, $"{Employees.Path}?teamId={kitchen}", cancellationToken);
        var inactive = await Employees.ReadAsync(company, $"{Employees.Path}?status=Inactive", cancellationToken);

        Numbers(first).ShouldBe(["P-1", "P-2"]);
        Numbers(second).ShouldBe(["P-3"]);
        second.GetProperty("next").ValueKind.ShouldBe(JsonValueKind.Null);
        Numbers(inKitchen).ShouldBe(["P-1", "P-2"]);
        Numbers(inactive).ShouldBeEmpty();
        first.GetProperty("items")[0].GetProperty("activated").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task AnEditNeedsTheCurrentVersion()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var (kitchen, _) = await Teams.CreateAsync(company, "Kitchen", cancellationToken);
        var (anna, _) = await Employees.AddAsync(company, "P-1", "anna", null, cancellationToken);
        var version = await Employees.VersionAsync(company, anna, cancellationToken);

        (await CodeAsync(Employees.EditAsync(company, anna, "Anna Meier", kitchen, null, cancellationToken), HttpStatusCode.PreconditionRequired))
            .ShouldBe("precondition-required");
        (await CodeAsync(Employees.EditAsync(company, anna, "Anna Meier", kitchen, "stale", cancellationToken), HttpStatusCode.PreconditionFailed))
            .ShouldBe("stale-version");
        var edited = await AnsweredAsync(Employees.EditAsync(company, anna, "Anna Meier", kitchen, version, cancellationToken));
        var repeated = await AnsweredAsync(Employees.EditAsync(company, anna, "Anna Meier", kitchen, version, cancellationToken));
        var cleared = await AnsweredAsync(Employees.EditAsync(company, anna, "Anna Meier", null, edited.GetProperty("version").GetString(), cancellationToken));

        edited.GetProperty("displayName").GetString().ShouldBe("Anna Meier");
        edited.GetProperty("teamId").GetGuid().ShouldBe(kitchen);
        repeated.GetProperty("version").GetString().ShouldBe(edited.GetProperty("version").GetString());
        cleared.GetProperty("teamId").ValueKind.ShouldBe(JsonValueKind.Null);
        (await CodeAsync(
            company.Admin.SendAsync(HttpMethod.Put, $"{Employees.Path}/{anna}", new { displayName = "Anna" }, cancellationToken, ifMatch: $"\"{cleared.GetProperty("version").GetString()}\""),
            HttpStatusCode.BadRequest)).ShouldBe("invalid-request");
    }

    [Fact]
    public async Task DeactivationEndsAccessFlagsTheOpenShiftAndRemovesManagement()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var employee = await People.ClockingEmployeeAsync(fixture, company, "dora", cancellationToken);
        var employeeId = await fixture.EmployeeIdAsync(employee.SignInName, cancellationToken);
        var (floor, floorVersion) = await Teams.CreateAsync(company, "Floor", cancellationToken);
        await Clocking.ClockNowAsync(employee, Clocking.In, HttpStatusCode.Created, cancellationToken);
        using (var promoted = await Teams.SetManagersAsync(company, floor, floorVersion, [employeeId], cancellationToken))
        {
            promoted.StatusCode.ShouldBe(HttpStatusCode.OK, await promoted.Content.ReadAsStringAsync(cancellationToken));
        }

        var managedVersion = await Teams.VersionAsync(company, floor, cancellationToken);

        var deactivated = await AnsweredAsync(company.Admin.PostAsync($"{Employees.Path}/{employeeId}/deactivate", null, cancellationToken));

        deactivated.GetProperty("status").GetString().ShouldBe("Inactive");
        deactivated.GetProperty("accountActive").GetBoolean().ShouldBeFalse();
        string.Equals(await Teams.VersionAsync(company, floor, cancellationToken), managedVersion, StringComparison.Ordinal).ShouldBeFalse();
        (await fixture.AuditAsync(company.Id, "employee.deactivated", cancellationToken)).ShouldHaveSingleItem();
        ((string)(await fixture.AuditAsync(company.Id, "shift.flagged", cancellationToken)).ShouldHaveSingleItem()[0]).ShouldContain("employee-deactivated");
        using (var status = await employee.Browser.GetAsync("/api/v1/me/status", cancellationToken))
        {
            status.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        (await fixture.ShiftsAsync(employee.SignInName, cancellationToken)).ShouldHaveSingleItem()[0].ShouldBe((byte)ShiftStatus.MissingClockOut);
        (await fixture.IsManagerAsync(employee.SignInName, cancellationToken)).ShouldBeFalse();
        (await Employees.ReadAsync(company, Teams.Path, cancellationToken))[0].GetProperty("managers").GetArrayLength().ShouldBe(0);
        using var browser = fixture.NewBrowser();
        (await CodeAsync(browser.PostAsync("/auth/sign-in", new { signInName = employee.SignInName, password = People.Password }, cancellationToken), HttpStatusCode.Forbidden))
            .ShouldBe("account-inactive");

        var reactivated = await AnsweredAsync(company.Admin.PostAsync($"{Employees.Path}/{employeeId}/reactivate", null, cancellationToken));

        reactivated.GetProperty("status").GetString().ShouldBe("Active");
        reactivated.GetProperty("accountActive").GetBoolean().ShouldBeTrue();
        (await browser.SignInAsync(employee.SignInName, People.Password, cancellationToken)).ShouldBe(BrowserClient.SignedIn);
    }

    [Fact]
    public async Task APasswordResetLeavesTheNewCodeAsTheOnlyWayIn()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var employee = await People.ClockingEmployeeAsync(fixture, company, "erin", cancellationToken);
        var employeeId = await fixture.EmployeeIdAsync(employee.SignInName, cancellationToken);
        await employee.Browser.EnrolAuthenticatorAsync(cancellationToken);
        using var passkey = new SoftwarePasskey();
        await employee.Browser.AddPasskeyAsync(passkey, cancellationToken);
        using var halfway = fixture.NewBrowser();
        (await halfway.SignInAsync(employee.SignInName, People.Password, cancellationToken)).ShouldBe(BrowserClient.Authenticator);

        var code = await ResetPasswordAsync(company, employeeId, cancellationToken);

        using (var status = await employee.Browser.GetAsync("/api/v1/me/status", cancellationToken))
        {
            status.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        using (var finished = await halfway.PostAsync("/auth/sign-in/authenticator", new { code = employee.Browser.CurrentCode(1) }, cancellationToken))
        {
            finished.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        (await halfway.SessionAsync(cancellationToken)).GetProperty("signedIn").GetBoolean().ShouldBeFalse();
        using (var passkeyBrowser = fixture.NewBrowser())
        {
            (await CodeAsync(passkeyBrowser.PasskeySignInResponseAsync(passkey, cancellationToken), HttpStatusCode.Unauthorized)).ShouldBe("invalid-credentials");
        }

        using var browser = fixture.NewBrowser();
        (await CodeAsync(browser.PostAsync("/auth/sign-in", new { signInName = employee.SignInName, password = People.Password }, cancellationToken), HttpStatusCode.Unauthorized))
            .ShouldBe("invalid-credentials");
        var read = await Employees.ReadAsync(company, $"{Employees.Path}/{employeeId}", cancellationToken);
        read.GetProperty("activated").GetBoolean().ShouldBeTrue();
        var personnelNumber = read.GetProperty("personnelNumber").GetString();
        (await CodeAsync(company.Admin.PostAsync(Employees.Path, new { personnelNumber, displayName = "Erin", localName = "erin" }, cancellationToken), HttpStatusCode.Conflict))
            .ShouldBe("personnel-number-taken");
        var audit = (string)(await fixture.AuditAsync(company.Id, "employee.password-reset", cancellationToken)).ShouldHaveSingleItem()[0];
        audit.ShouldContain("\"WasActivated\":true");
        audit.ShouldContain("\"Passkeys\":1");
        audit.ShouldNotContain(code);
        audit.ShouldNotContain(code.Replace("-", string.Empty, StringComparison.Ordinal));

        await browser.ActivateAsync(employee.SignInName, code, ChosenAfterReset, cancellationToken);

        (await browser.SignInAsync(employee.SignInName, ChosenAfterReset, cancellationToken)).ShouldBe(BrowserClient.Authenticator);
    }

    [Fact]
    public async Task ALostCodeIsReplacedAndADeactivatedEmployeeIsNotReset()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var hired = await People.HiredEmployeeAsync(company, "hana", cancellationToken);
        var employeeId = await fixture.EmployeeIdAsync(hired.SignInName, cancellationToken);
        using var browser = fixture.NewBrowser();
        for (var attempt = 0; attempt < 5; attempt++)
        {
            (await CodeAsync(browser.PostAsync("/auth/activate", new { signInName = hired.SignInName, code = "AAAA-BBBB-CCCC", password = People.Password }, cancellationToken), HttpStatusCode.BadRequest))
                .ShouldBe("activation-code-invalid");
        }

        (await CodeAsync(browser.PostAsync("/auth/activate", new { signInName = hired.SignInName, code = hired.Code, password = People.Password }, cancellationToken), HttpStatusCode.BadRequest))
            .ShouldBe("activation-code-invalid");

        var code = await ResetPasswordAsync(company, employeeId, cancellationToken);

        (await CodeAsync(browser.PostAsync("/auth/activate", new { signInName = hired.SignInName, code = hired.Code, password = People.Password }, cancellationToken), HttpStatusCode.BadRequest))
            .ShouldBe("activation-code-invalid");
        await browser.ActivateAsync(hired.SignInName, code, People.Password, cancellationToken);
        ((string)(await fixture.AuditAsync(company.Id, "employee.password-reset", cancellationToken)).ShouldHaveSingleItem()[0]).ShouldContain("\"WasActivated\":false");
        await AnsweredAsync(company.Admin.PostAsync($"{Employees.Path}/{employeeId}/deactivate", null, cancellationToken));

        (await CodeAsync(company.Admin.PostAsync($"{Employees.Path}/{employeeId}/activation-code", null, cancellationToken), HttpStatusCode.Conflict))
            .ShouldBe("employee-inactive");
        (await CodeAsync(company.Admin.PostAsync($"{Employees.Path}/{employeeId}/second-factor/reset", null, cancellationToken), HttpStatusCode.Conflict))
            .ShouldBe("employee-inactive");
    }

    [Fact]
    public async Task ASecondFactorResetRemovesTheAuthenticatorAndPasskeys()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var employee = await People.ClockingEmployeeAsync(fixture, company, "fritz", cancellationToken);
        var employeeId = await fixture.EmployeeIdAsync(employee.SignInName, cancellationToken);
        await employee.Browser.EnrolAuthenticatorAsync(cancellationToken);
        using var passkey = new SoftwarePasskey();
        await employee.Browser.AddPasskeyAsync(passkey, cancellationToken);
        var (floor, floorVersion) = await Teams.CreateAsync(company, "Floor", cancellationToken);
        using (var promoted = await Teams.SetManagersAsync(company, floor, floorVersion, [employeeId], cancellationToken))
        {
            promoted.StatusCode.ShouldBe(HttpStatusCode.OK, await promoted.Content.ReadAsStringAsync(cancellationToken));
        }

        using (var pending = await employee.Browser.PostAsync("/auth/mfa/authenticator", null, cancellationToken))
        {
            pending.StatusCode.ShouldBe(HttpStatusCode.OK, await pending.Content.ReadAsStringAsync(cancellationToken));
        }

        var version = await Employees.VersionAsync(company, employeeId, cancellationToken);
        (await SecondFactorsAsync(employee.SignInName, cancellationToken)).Select(row => (string)row[0]).Order(StringComparer.Ordinal)
            .ShouldBe(["AuthenticatorKey", "Passkey", "PendingAuthenticatorKey", "RecoveryCodes"]);

        var reset = await AnsweredAsync(company.Admin.PostAsync($"{Employees.Path}/{employeeId}/second-factor/reset", null, cancellationToken));

        string.Equals(reset.GetProperty("version").GetString(), version, StringComparison.Ordinal).ShouldBeFalse();
        (await SecondFactorsAsync(employee.SignInName, cancellationToken)).ShouldBeEmpty();
        using (var status = await employee.Browser.GetAsync("/api/v1/me/status", cancellationToken))
        {
            status.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        using var passkeyBrowser = fixture.NewBrowser();
        using (var refused = await passkeyBrowser.PasskeySignInResponseAsync(passkey, cancellationToken))
        {
            refused.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        var audit = (string)(await fixture.AuditAsync(company.Id, "employee.second-factor-reset", cancellationToken)).ShouldHaveSingleItem()[0];
        audit.ShouldContain("\"Authenticator\":true");
        audit.ShouldContain("\"Passkeys\":1");
        using var browser = fixture.NewBrowser();

        (await browser.SignInAsync(employee.SignInName, People.Password, cancellationToken)).ShouldBe(BrowserClient.EnrolMfa);

        (await browser.SessionAsync(cancellationToken)).GetProperty("mfaEnrolled").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task AResetFromAnAdminSessionWithAnOldStampIsRefused()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var hired = await People.HiredEmployeeAsync(company, "ivy", cancellationToken);
        var employeeId = await fixture.EmployeeIdAsync(hired.SignInName, cancellationToken);
        using var admin = fixture.NewBrowser();
        (await admin.SignInAsync(company.AdminSignInName, People.Password, cancellationToken)).ShouldBe(BrowserClient.Authenticator);
        using (var step = await admin.PostAsync("/auth/sign-in/authenticator", new { code = company.Admin.CurrentCode(1) }, cancellationToken))
        {
            step.StatusCode.ShouldBe(HttpStatusCode.OK, await step.Content.ReadAsStringAsync(cancellationToken));
        }

        var issued = Stopwatch.GetTimestamp();
        await fixture.ExecuteAsync(
            "UPDATE [AspNetUsers] SET [SecurityStamp] = CONVERT(nvarchar(36), NEWID()) WHERE [UserName] = @name;",
            cancellationToken,
            new SqlParameter("@name", company.AdminSignInName));

        foreach (var path in new[] { $"{Employees.Path}/{employeeId}/activation-code", $"{Employees.Path}/{employeeId}/second-factor/reset" })
        {
            var quick = Stopwatch.GetElapsedTime(issued) < BrowserClient.WellWithinTheStampInterval;
            using var refused = await admin.PostAsync(path, null, cancellationToken);
            await BrowserClient.ShouldRefuseAStaleSessionAsync(refused, quick, path, cancellationToken);
        }

        (await fixture.AuditAsync(company.Id, "employee.password-reset", cancellationToken)).ShouldBeEmpty();
        (await fixture.AuditAsync(company.Id, "employee.second-factor-reset", cancellationToken)).ShouldBeEmpty();
        using var browser = fixture.NewBrowser();
        await browser.ActivateAsync(hired.SignInName, hired.Code, People.Password, cancellationToken);
    }

    private Task<List<object[]>> SecondFactorsAsync(string signInName, CancellationToken cancellationToken) =>
        fixture.QueryAsync(
            """
            SELECT t.[Name] FROM [AspNetUserTokens] t JOIN [AspNetUsers] u ON u.[Id] = t.[UserId]
            WHERE u.[UserName] = @name AND t.[Name] IN (N'AuthenticatorKey', N'RecoveryCodes', N'PendingAuthenticatorKey')
            UNION ALL
            SELECT N'Passkey' FROM [AspNetUserPasskeys] p JOIN [AspNetUsers] u ON u.[Id] = p.[UserId] WHERE u.[UserName] = @name;
            """,
            cancellationToken,
            new SqlParameter("@name", signInName));

    private static async Task<string> ResetPasswordAsync(People.Company company, Guid employee, CancellationToken cancellationToken)
    {
        using var response = await company.Admin.PostAsync($"{Employees.Path}/{employee}/activation-code", null, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
        var issued = JsonSerializer.Deserialize<JsonElement>(body);
        issued.GetProperty("employeeId").GetGuid().ShouldBe(employee);
        return issued.GetProperty("activationCode").GetString()!;
    }

    private static string?[] Numbers(JsonElement page) =>
        [.. page.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("personnelNumber").GetString())];

    private static async Task<JsonElement> AnsweredAsync(Task<HttpResponseMessage> sending)
    {
        using var response = await sending;
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        response.Headers.ETag.ShouldNotBeNull();
        return JsonSerializer.Deserialize<JsonElement>(body);
    }

    private static async Task<string?> CodeAsync(Task<HttpResponseMessage> sending, HttpStatusCode expected)
    {
        using var response = await sending;
        response.StatusCode.ShouldBe(expected, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return await BrowserClient.ProblemCodeAsync(response, TestContext.Current.CancellationToken);
    }
}
