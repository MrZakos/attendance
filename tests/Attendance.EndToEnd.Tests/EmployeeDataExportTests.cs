using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Data.SqlClient;

namespace Attendance.EndToEnd.Tests;

[Collection(SerialClocking.Name)]
public sealed class EmployeeDataExportTests
{
    private readonly AppHostFixture _fixture;

    public EmployeeDataExportTests(AppHostFixture fixture)
    {
        _fixture = fixture;
        fixture.TimeSources.Reset();
    }

    [Fact]
    public async Task TheFileHoldsThePersonsRecordsAndNoSecret()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(_fixture, cancellationToken);
        var anna = await People.ClockingEmployeeAsync(_fixture, company, "anna", cancellationToken);
        using var passkey = new SoftwarePasskey();
        await WorkADayAsync(company, anna, passkey, cancellationToken);

        var employee = await _fixture.EmployeeIdAsync(anna.SignInName, cancellationToken);
        var dayBefore = ZurichToday();
        using var response = await company.Admin.GetAsync(PathOf(employee), cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/json");
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
        using var document = JsonDocument.Parse(body);
        new[] { FileNameOn(document.RootElement, dayBefore), FileNameOn(document.RootElement, ZurichToday()) }
            .Contains(response.Content.Headers.ContentDisposition!.FileName!.Trim('"'), StringComparer.Ordinal)
            .ShouldBeTrue();
        ShouldHoldAnnasRecords(document.RootElement, anna);
        (await _fixture.AuditAsync(company.Id, "employee.data-exported", cancellationToken)).Count.ShouldBe(1);
        await ShouldHoldNoSecretAsync(body, document.RootElement, anna, passkey, cancellationToken);
    }

    [Fact]
    public async Task WhatAManagerDidToAColleagueKeepsOnlyTheTimeAndTheAction()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(_fixture, cancellationToken);
        var (kitchen, version) = await Teams.CreateAsync(company, "Kitchen", cancellationToken);
        var (manager, managerId) = await Crew.ManagerAsync(_fixture, company, kitchen, version, cancellationToken);
        var colleague = await Crew.HireAsync(company, "ben", kitchen, cancellationToken);
        Guid colleaguesShift;
        using (manager)
        {
            colleaguesShift = (await ManualShifts.AddedAsync(manager, colleague.EmployeeId, "2026-11-30T08:00", "2026-11-30T12:00", cancellationToken))
                .GetProperty("shiftId").GetGuid();
        }

        var export = await ExportAsync(company, managerId, cancellationToken);

        var added = export.GetProperty("auditEvents").EnumerateArray().Single(entry => Is(entry, "action", "shift.added"));
        added.GetProperty("actor").GetString().ShouldBe("self");
        added.GetProperty("entity").ValueKind.ShouldBe(JsonValueKind.Null);
        added.GetProperty("data").ValueKind.ShouldBe(JsonValueKind.Null);
        export.GetRawText().ShouldNotContain(colleaguesShift.ToString("N"), Case.Insensitive);
        export.GetProperty("managedTeams").EnumerateArray().ShouldHaveSingleItem().GetProperty("name").GetString().ShouldBe("Kitchen");
        export.GetProperty("shifts").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task OnlyAdminsExportAndADeactivatedEmployeeCanBeExported()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(_fixture, cancellationToken);
        var (kitchen, version) = await Teams.CreateAsync(company, "Kitchen", cancellationToken);
        var (manager, _) = await Crew.ManagerAsync(_fixture, company, kitchen, version, cancellationToken);
        var ben = await Crew.HireAsync(company, "ben", kitchen, cancellationToken);
        using (manager)
        using (var bensBrowser = await Crew.SignedInAsync(_fixture, ben, cancellationToken))
        {
            (await ManualShifts.StatusOf(manager.GetAsync(PathOf(ben.EmployeeId), cancellationToken))).ShouldBe(HttpStatusCode.Forbidden);
            (await ManualShifts.StatusOf(bensBrowser.GetAsync(PathOf(ben.EmployeeId), cancellationToken))).ShouldBe(HttpStatusCode.Forbidden);
        }

        using (var deactivated = await company.Admin.PostAsync($"{Employees.Path}/{ben.EmployeeId}/deactivate", null, cancellationToken))
        {
            deactivated.StatusCode.ShouldBe(HttpStatusCode.OK, await deactivated.Content.ReadAsStringAsync(cancellationToken));
        }

        var export = await ExportAsync(company, ben.EmployeeId, cancellationToken);

        export.GetProperty("employee").GetProperty("status").GetString().ShouldBe("Inactive");
        export.GetProperty("employee").GetProperty("accountActive").GetBoolean().ShouldBeFalse();
        (await ManualShifts.StatusOf(company.Admin.GetAsync(PathOf(Guid.NewGuid()), cancellationToken))).ShouldBe(HttpStatusCode.NotFound);
        (await _fixture.AuditAsync(company.Id, "employee.data-exported", cancellationToken)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task ThousandsOfShiftsComeBackInOneAnswer()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(_fixture, cancellationToken);
        var ben = await Crew.HireAsync(company, "ben", null, cancellationToken);
        var first = new DateTimeOffset(2019, 1, 7, 8, 0, 0, TimeSpan.FromHours(1));
        var shifts = Enumerable.Range(0, 2_500)
            .Select(day => Crew.Flagged(company, ben.EmployeeId, first.AddDays(day).ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture)))
            .ToList();
        await Crew.InsertAsync(_fixture, company, shifts, cancellationToken);

        var export = await ExportAsync(company, ben.EmployeeId, cancellationToken);

        export.GetProperty("shifts").GetArrayLength().ShouldBe(2_500);
    }

    private const string LeftEarly = "Left at half past four";

    private static string PathOf(Guid employee) => $"{Employees.Path}/{employee}/data-export";

    private static DateOnly ZurichToday() => DateOnly.FromDateTime(FakeTimeSources.ZurichNow().DateTime);

    private static string FileNameOn(JsonElement root, DateOnly day)
    {
        var personnelNumber = root.GetProperty("employee").GetProperty("personnelNumber").GetString()!;
        return string.Create(CultureInfo.InvariantCulture, $"employee-data-{personnelNumber.Replace('/', '_')}-{day:yyyy-MM-dd}.json");
    }

    private static IEnumerable<string> TextsOf(JsonElement element) =>
        element.ValueKind switch
        {
            JsonValueKind.Object => element.EnumerateObject().SelectMany(property => TextsOf(property.Value).Prepend(property.Name)),
            JsonValueKind.Array => element.EnumerateArray().SelectMany(TextsOf),
            JsonValueKind.String => [element.GetString()!],
            _ => [element.GetRawText()],
        };

    private static void ShouldHoldAnnasRecords(JsonElement root, People.ClockingEmployee anna)
    {
        root.GetProperty("employee").GetProperty("signInName").GetString().ShouldBe(anna.SignInName, StringCompareShould.IgnoreCase);
        var account = root.GetProperty("account");
        account.GetProperty("authenticator").GetBoolean().ShouldBeTrue();
        account.GetProperty("recoveryCodesLeft").GetInt32().ShouldBe(anna.Browser.RecoveryCodes.Count);
        account.GetProperty("passkeys").EnumerateArray().ShouldHaveSingleItem().GetProperty("name").GetString().ShouldBe("Test passkey");
        account.GetProperty("sessions").GetArrayLength().ShouldBeGreaterThan(0);
        var shift = root.GetProperty("shifts").EnumerateArray().ShouldHaveSingleItem();
        shift.GetProperty("punches").GetArrayLength().ShouldBe(2);
        var change = shift.GetProperty("corrections").EnumerateArray().ShouldHaveSingleItem();
        change.GetProperty("reason").GetString().ShouldBe(LeftEarly);
        change.GetProperty("actorName").GetString().ShouldBe("Company Admin");
        var events = root.GetProperty("auditEvents").EnumerateArray().ToList();
        events.ShouldContain(entry => Is(entry, "action", "clock.in") && Is(entry, "actor", "self"));
        events.ShouldContain(entry => Is(entry, "action", "shift.corrected") && Is(entry, "actor", "Company Admin"));
    }

    private async Task WorkADayAsync(People.Company company, People.ClockingEmployee anna, SoftwarePasskey passkey, CancellationToken cancellationToken)
    {
        await anna.Browser.EnrolAuthenticatorAsync(cancellationToken);
        await anna.Browser.AddPasskeyAsync(passkey, cancellationToken);
        await _fixture.ClockAtAsync(anna, Clocking.In, "2026-11-02T08:00:00+01:00", HttpStatusCode.Created, cancellationToken);
        var shift = await _fixture.ClockAtAsync(anna, Clocking.Out, "2026-11-02T17:00:00+01:00", HttpStatusCode.OK, cancellationToken);
        _fixture.TimeSources.Reset();
        using var corrected = await ManualShifts.CorrectAsync(
            company.Admin,
            shift.GetProperty("shiftId").GetGuid(),
            shift.GetProperty("version").GetString(),
            new { end = "2026-11-02T16:30", reason = LeftEarly },
            cancellationToken);
        corrected.StatusCode.ShouldBe(HttpStatusCode.OK, await corrected.Content.ReadAsStringAsync(cancellationToken));
    }

    private async Task ShouldHoldNoSecretAsync(string body, JsonElement root, People.ClockingEmployee anna, SoftwarePasskey passkey, CancellationToken cancellationToken)
    {
        var secrets = await SecretsAsync(anna.SignInName, cancellationToken);
        secrets.AddRange([anna.Browser.AuthenticatorKey!, passkey.CredentialId, .. anna.Browser.RecoveryCodes]);
        secrets.Count.ShouldBeGreaterThan(8);
        var values = string.Join('\n', TextsOf(root));
        foreach (var secret in secrets)
        {
            body.ShouldNotContain(secret, Case.Insensitive);
            values.ShouldNotContain(secret, Case.Insensitive);
        }
    }

    private static bool Is(JsonElement entry, string property, string value) =>
        string.Equals(entry.GetProperty(property).GetString(), value, StringComparison.Ordinal);

    private static async Task<JsonElement> ExportAsync(People.Company company, Guid employee, CancellationToken cancellationToken)
    {
        using var response = await company.Admin.GetAsync(PathOf(employee), cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        using var document = JsonDocument.Parse(body);
        return document.RootElement.Clone();
    }

    private async Task<List<string>> SecretsAsync(string signInName, CancellationToken cancellationToken)
    {
        var account = (await _fixture.QueryAsync(
            "SELECT [Id], [PasswordHash], [SecurityStamp], [ConcurrencyStamp] FROM [AspNetUsers] WHERE [NormalizedUserName] = UPPER(@name);",
            cancellationToken,
            new SqlParameter("@name", signInName))).Single();
        var user = (Guid)account[0];
        var secrets = account.Skip(1).OfType<string>().ToList();
        secrets.AddRange((await RowsAsync("SELECT [Value] FROM [AspNetUserTokens] WHERE [UserId] = @user;", user, cancellationToken)).OfType<string>());
        secrets.AddRange((await RowsAsync("SELECT [Key] FROM [AuthSessions] WHERE [UserId] = @user;", user, cancellationToken))
            .OfType<Guid>()
            .SelectMany(key => new[] { key.ToString("D"), key.ToString("N") }));
        secrets.AddRange((await RowsAsync("SELECT [CodeHash] FROM [ActivationCodes] WHERE [UserId] = @user;", user, cancellationToken)).OfType<string>());
        secrets.AddRange((await RowsAsync(
            "SELECT e.[ProviderResponse] FROM [ClockEvents] e JOIN [Employees] p ON p.[TenantId] = e.[TenantId] AND p.[Id] = e.[EmployeeId] WHERE p.[UserId] = @user;",
            user,
            cancellationToken)).OfType<string>());
        return [.. secrets.Where(secret => secret.Length >= 8)];
    }

    private async Task<IEnumerable<object>> RowsAsync(string sql, Guid user, CancellationToken cancellationToken) =>
        (await _fixture.QueryAsync(sql, cancellationToken, new SqlParameter("@user", user))).Select(row => row[0]);
}
