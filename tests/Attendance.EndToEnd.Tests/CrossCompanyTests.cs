using System.Net;
using System.Text.Json.Nodes;

namespace Attendance.EndToEnd.Tests;

public sealed class CrossCompanyTests(AppHostFixture fixture)
{
    private const string ClientChosenKey = "Idempotency-Key";

    private static readonly string[] OperatorOnly =
    [
        "POST /api/v1/platform/tenants/{id}/admins path:id",
        "POST /api/v1/platform/tenants/{id}/suspend path:id",
        "POST /api/v1/platform/tenants/{id}/resume path:id",
    ];

    [Fact]
    public async Task EveryIdInTheContractIsNotFoundForAnotherCompany()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var attempts = Attempts(await SetUpAsync(cancellationToken), cancellationToken);
        var contract = IdsIn(JsonNode.Parse(await File.ReadAllTextAsync(RepositoryFiles.PathOf("docs", "openapi", "v1.json"), cancellationToken))!).ToList();

        OperatorOnly.Where(id => !contract.Contains(id, StringComparer.Ordinal)).ShouldBeEmpty();
        attempts.Select(attempt => attempt.Contract).Order(StringComparer.Ordinal)
            .ShouldBe(contract.Except(OperatorOnly, StringComparer.Ordinal).Order(StringComparer.Ordinal));
        foreach (var attempt in attempts)
        {
            using (var own = await attempt.Own())
            {
                own.IsSuccessStatusCode.ShouldBeTrue($"{attempt.Contract}: {await own.Content.ReadAsStringAsync(cancellationToken)}");
            }

            using var other = await attempt.Theirs();
            other.StatusCode.ShouldBe(HttpStatusCode.NotFound, $"{attempt.Contract}: {await other.Content.ReadAsStringAsync(cancellationToken)}");
            (await BrowserClient.ProblemCodeAsync(other, cancellationToken)).ShouldBe("not-found", attempt.Contract);
        }
    }

    private async Task<Setting> SetUpAsync(CancellationToken cancellationToken)
    {
        var mine = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var theirs = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var (myTeam, _) = await Teams.CreateAsync(mine, "Mine", cancellationToken);
        var (theirTeam, theirVersion) = await Teams.CreateAsync(theirs, "Theirs", cancellationToken);
        var myEmployee = await fixture.EmployeeIdAsync((await People.HiredEmployeeAsync(mine, "una", cancellationToken)).SignInName, cancellationToken);
        var theirEmployee = await fixture.EmployeeIdAsync((await People.HiredEmployeeAsync(theirs, "tim", cancellationToken)).SignInName, cancellationToken);
        var myPerson = await fixture.EmployeeIdAsync((await People.HiredEmployeeAsync(mine, "uli", cancellationToken)).SignInName, cancellationToken);
        var shifts = new Shifts(
            await ShiftIdAsync(mine, myEmployee, "2026-11-02", cancellationToken),
            await ShiftIdAsync(mine, myEmployee, "2026-11-03", cancellationToken),
            await ShiftIdAsync(theirs, theirEmployee, "2026-11-02", cancellationToken));
        return new Setting(mine, theirs, myTeam, theirTeam, theirVersion, myEmployee, theirEmployee, myPerson, shifts);
    }

    private static Attempt[] Attempts(Setting setting, CancellationToken cancellationToken)
    {
        var (mine, _, myTeam, theirTeam, theirVersion, myEmployee, theirEmployee, myPerson, _) = setting;
        return
        [
            new(
                "PATCH /api/v1/teams/{id} path:id",
                async () => await mine.Admin.SendAsync(
                    HttpMethod.Patch,
                    $"{Teams.Path}/{myTeam}",
                    new { name = "Renamed" },
                    cancellationToken,
                    ifMatch: $"\"{await Teams.VersionAsync(mine, myTeam, cancellationToken)}\""),
                () => mine.Admin.SendAsync(HttpMethod.Patch, $"{Teams.Path}/{theirTeam}", new { name = "Taken" }, cancellationToken, ifMatch: $"\"{theirVersion}\"")),
            new(
                "PUT /api/v1/teams/{id}/managers path:id",
                async () => await Teams.SetManagersAsync(mine, myTeam, await Teams.VersionAsync(mine, myTeam, cancellationToken), [], cancellationToken),
                () => Teams.SetManagersAsync(mine, theirTeam, theirVersion, [], cancellationToken)),
            new(
                "PUT /api/v1/teams/{id}/managers body:employeeIds",
                async () => await Teams.SetManagersAsync(mine, myTeam, await Teams.VersionAsync(mine, myTeam, cancellationToken), [myEmployee], cancellationToken),
                async () => await Teams.SetManagersAsync(mine, myTeam, await Teams.VersionAsync(mine, myTeam, cancellationToken), [theirEmployee], cancellationToken)),
            new(
                "GET /api/v1/employees query:teamId",
                () => mine.Admin.GetAsync($"{Employees.Path}?teamId={myTeam}", cancellationToken),
                () => mine.Admin.GetAsync($"{Employees.Path}?teamId={theirTeam}", cancellationToken)),
            new(
                "GET /api/v1/employees/{id} path:id",
                () => mine.Admin.GetAsync($"{Employees.Path}/{myPerson}", cancellationToken),
                () => mine.Admin.GetAsync($"{Employees.Path}/{theirEmployee}", cancellationToken)),
            new(
                "PUT /api/v1/employees/{id} path:id",
                async () => await Employees.EditAsync(mine, myPerson, "Uli Muster", null, await Employees.VersionAsync(mine, myPerson, cancellationToken), cancellationToken),
                () => Employees.EditAsync(mine, theirEmployee, "Taken", null, "any", cancellationToken)),
            new(
                "PUT /api/v1/employees/{id} body:teamId",
                async () => await Employees.EditAsync(mine, myPerson, "Uli Muster", myTeam, await Employees.VersionAsync(mine, myPerson, cancellationToken), cancellationToken),
                async () => await Employees.EditAsync(mine, myPerson, "Uli Muster", theirTeam, await Employees.VersionAsync(mine, myPerson, cancellationToken), cancellationToken)),
            new(
                "POST /api/v1/employees/{id}/deactivate path:id",
                () => mine.Admin.PostAsync($"{Employees.Path}/{myPerson}/deactivate", null, cancellationToken),
                () => mine.Admin.PostAsync($"{Employees.Path}/{theirEmployee}/deactivate", null, cancellationToken)),
            new(
                "POST /api/v1/employees/{id}/reactivate path:id",
                () => mine.Admin.PostAsync($"{Employees.Path}/{myPerson}/reactivate", null, cancellationToken),
                () => mine.Admin.PostAsync($"{Employees.Path}/{theirEmployee}/reactivate", null, cancellationToken)),
            new(
                "POST /api/v1/employees/{id}/activation-code path:id",
                () => mine.Admin.PostAsync($"{Employees.Path}/{myPerson}/activation-code", null, cancellationToken),
                () => mine.Admin.PostAsync($"{Employees.Path}/{theirEmployee}/activation-code", null, cancellationToken)),
            new(
                "POST /api/v1/employees/{id}/second-factor/reset path:id",
                () => mine.Admin.PostAsync($"{Employees.Path}/{myPerson}/second-factor/reset", null, cancellationToken),
                () => mine.Admin.PostAsync($"{Employees.Path}/{theirEmployee}/second-factor/reset", null, cancellationToken)),
            new(
                "POST /api/v1/employees body:teamId",
                () => mine.Admin.PostAsync("/api/v1/employees", new { personnelNumber = "P-9001", displayName = "Ida", localName = "ida", teamId = myTeam }, cancellationToken),
                () => mine.Admin.PostAsync("/api/v1/employees", new { personnelNumber = "P-9002", displayName = "Ivo", localName = "ivo", teamId = theirTeam }, cancellationToken)),
            .. ShiftAttempts(setting, cancellationToken),
            .. DataExportAttempts(setting, cancellationToken),
        ];
    }

    private static Attempt[] DataExportAttempts(Setting setting, CancellationToken cancellationToken)
    {
        var (mine, _, _, _, _, _, theirEmployee, myPerson, _) = setting;
        return
        [
            new(
                "GET /api/v1/employees/{id}/data-export path:id",
                () => mine.Admin.GetAsync($"{Employees.Path}/{myPerson}/data-export", cancellationToken),
                () => mine.Admin.GetAsync($"{Employees.Path}/{theirEmployee}/data-export", cancellationToken)),
        ];
    }

    private static Attempt[] ShiftAttempts(Setting setting, CancellationToken cancellationToken)
    {
        var (mine, _, myTeam, theirTeam, _, myEmployee, theirEmployee, _, (myShift, myVoidableShift, theirShift)) = setting;
        return
        [
            new(
                "POST /api/v1/attendance/shifts body:employeeId",
                () => ManualShifts.AddAsync(mine.Admin, myEmployee, "2026-11-04T08:00", "2026-11-04T12:00", cancellationToken),
                () => ManualShifts.AddAsync(mine.Admin, theirEmployee, "2026-11-04T08:00", "2026-11-04T12:00", cancellationToken)),
            new(
                "PATCH /api/v1/attendance/shifts/{id} path:id",
                () => ManualShifts.CorrectAsync(mine.Admin, myShift, "0", new { end = "2026-11-02T13:00", reason = ManualShifts.Reason }, cancellationToken),
                () => ManualShifts.CorrectAsync(mine.Admin, theirShift, "0", new { end = "2026-11-02T13:00", reason = ManualShifts.Reason }, cancellationToken)),
            new(
                "POST /api/v1/attendance/shifts/{id}/void path:id",
                () => ManualShifts.VoidAsync(mine.Admin, myVoidableShift, "0", ManualShifts.Reason, cancellationToken),
                () => ManualShifts.VoidAsync(mine.Admin, theirShift, "0", ManualShifts.Reason, cancellationToken)),
            new(
                "GET /api/v1/attendance/shifts/{id}/history path:id",
                () => mine.Admin.GetAsync($"{ManualShifts.Path}/{myShift}/history", cancellationToken),
                () => mine.Admin.GetAsync($"{ManualShifts.Path}/{theirShift}/history", cancellationToken)),
            new(
                "GET /api/v1/attendance/shifts query:employeeId",
                () => mine.Admin.GetAsync($"{ManualShifts.Path}?from=2026-11-01&to=2026-11-30&employeeId={myEmployee}", cancellationToken),
                () => mine.Admin.GetAsync($"{ManualShifts.Path}?from=2026-11-01&to=2026-11-30&employeeId={theirEmployee}", cancellationToken)),
            new(
                "GET /api/v1/attendance/shifts query:teamId",
                () => mine.Admin.GetAsync($"{ManualShifts.Path}?from=2026-11-01&to=2026-11-30&teamId={myTeam}", cancellationToken),
                () => mine.Admin.GetAsync($"{ManualShifts.Path}?from=2026-11-01&to=2026-11-30&teamId={theirTeam}", cancellationToken)),
            new(
                "GET /api/v1/attendance/presence query:teamId",
                () => mine.Admin.GetAsync($"/api/v1/attendance/presence?teamId={myTeam}", cancellationToken),
                () => mine.Admin.GetAsync($"/api/v1/attendance/presence?teamId={theirTeam}", cancellationToken)),
        ];
    }

    private static async Task<Guid> ShiftIdAsync(People.Company company, Guid employee, string day, CancellationToken cancellationToken) =>
        (await ManualShifts.AddedAsync(company.Admin, employee, $"{day}T08:00", $"{day}T12:00", cancellationToken)).GetProperty("shiftId").GetGuid();

    private static IEnumerable<string> IdsIn(JsonNode document)
    {
        var schemas = document["components"]?["schemas"]?.AsObject();
        foreach (var (path, operations) in document["paths"]!.AsObject())
        {
            foreach (var (method, operation) in operations!.AsObject())
            {
                var name = $"{method.ToUpperInvariant()} {path}";
                foreach (var parameter in operation!["parameters"]?.AsArray() ?? [])
                {
                    var parameterName = (string)parameter!["name"]!;
                    if (IsId(parameter["schema"]) && !string.Equals(parameterName, ClientChosenKey, StringComparison.OrdinalIgnoreCase))
                    {
                        yield return $"{name} {(string)parameter["in"]!}:{parameterName}";
                    }
                }

                var reference = (string?)operation["requestBody"]?["content"]?["application/json"]?["schema"]?["$ref"];
                if (reference is not null && schemas?[reference.Split('/')[^1]]?["properties"]?.AsObject() is { } properties)
                {
                    foreach (var (property, schema) in properties)
                    {
                        if (IsId(schema) || IsId(schema?["items"]))
                        {
                            yield return $"{name} body:{property}";
                        }
                    }
                }
            }
        }
    }

    private static bool IsId(JsonNode? schema) => string.Equals((string?)schema?["format"], "uuid", StringComparison.Ordinal);

    private sealed record Attempt(string Contract, Func<Task<HttpResponseMessage>> Own, Func<Task<HttpResponseMessage>> Theirs);

    private sealed record Setting(
        People.Company Mine,
        People.Company Theirs,
        Guid MyTeam,
        Guid TheirTeam,
        string TheirVersion,
        Guid MyEmployee,
        Guid TheirEmployee,
        Guid MyPerson,
        Shifts Shifts);

    private sealed record Shifts(Guid Mine, Guid MyVoidable, Guid Theirs);
}
