using System.Globalization;
using System.Net;
using System.Text.Json;
using Attendance.Domain.Identity;
using Attendance.Domain.Shifts;
using Attendance.Domain.Time;

namespace Attendance.EndToEnd.Tests;

public sealed class ShiftCorrectionTests(AppHostFixture fixture)
{
    [Fact]
    public async Task ManualShiftsAcrossTheClockChangesOf2026CountRealHours()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var spring = (await HireAsync(company, "sven", null, cancellationToken)).EmployeeId;
        var autumn = (await HireAsync(company, "anja", null, cancellationToken)).EmployeeId;

        (await SecondsAsync(company, spring, "2026-03-28T22:00", "2026-03-29T06:00", cancellationToken)).ShouldBe(7 * 3600);
        (await SecondsAsync(company, autumn, "2026-10-24T22:00", "2026-10-25T06:00", cancellationToken)).ShouldBe(9 * 3600);
        (await SecondsAsync(company, spring, "2026-10-25T02:30+02:00", "2026-10-25T02:30+01:00", cancellationToken)).ShouldBe(3600);
    }

    [Theory]
    [InlineData("2026-03-29T02:30")]
    [InlineData("2027-03-28T02:30")]
    public async Task AManualTimeInTheSkippedHourIsRefused(string start)
    {
        var problem = await RefusedStartAsync(start, TestContext.Current.CancellationToken);

        problem.GetProperty("code").GetString().ShouldBe("time-skipped");
    }

    [Theory]
    [InlineData("2026-10-25T02:30")]
    [InlineData("2027-10-31T02:30")]
    public async Task AManualTimeInTheRepeatedHourNeedsItsOffset(string start)
    {
        var problem = await RefusedStartAsync(start, TestContext.Current.CancellationToken);

        problem.GetProperty("code").GetString().ShouldBe("offset-required");
        problem.GetProperty("offsets").EnumerateArray().Select(offset => offset.GetString()).ShouldBe(["+02:00", "+01:00"]);
    }

    [Fact]
    public async Task ADoubleSubmittedManualShiftGivesOneShift()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var worker = (await HireAsync(company, "dora", null, cancellationToken)).EmployeeId;
        var key = Guid.NewGuid();

        using var first = await ManualShifts.AddAsync(company.Admin, worker, "2026-11-30T08:00", "2026-11-30T12:00", cancellationToken, key);
        using var again = await ManualShifts.AddAsync(company.Admin, worker, "2026-11-30T08:00", "2026-11-30T12:00", cancellationToken, key);
        using var other = await ManualShifts.AddAsync(company.Admin, worker, "2026-11-30T13:00", "2026-11-30T17:00", cancellationToken, key);

        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        again.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await again.Content.ReadAsStringAsync(cancellationToken)).ShouldBe(await first.Content.ReadAsStringAsync(cancellationToken));
        other.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await BrowserClient.ProblemCodeAsync(other, cancellationToken)).ShouldBe("idempotency-key-reused");
    }

    [Fact]
    public async Task ACorrectionNeedsTheVersionItRead()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var worker = (await HireAsync(company, "ivan", null, cancellationToken)).EmployeeId;
        var shift = (await ManualShifts.AddedAsync(company.Admin, worker, "2026-11-30T08:00", "2026-11-30T12:00", cancellationToken)).GetProperty("shiftId").GetGuid();
        var later = new { end = "2026-11-30T13:00", reason = "Stayed for the delivery" };

        using (var unversioned = await ManualShifts.CorrectAsync(company.Admin, shift, null, later, cancellationToken))
        {
            unversioned.StatusCode.ShouldBe(HttpStatusCode.PreconditionRequired);
        }

        using (var corrected = await ManualShifts.CorrectAsync(company.Admin, shift, "0", later, cancellationToken))
        {
            corrected.StatusCode.ShouldBe(HttpStatusCode.OK, await corrected.Content.ReadAsStringAsync(cancellationToken));
            var body = await corrected.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
            body.GetProperty("durationSeconds").GetInt64().ShouldBe(5 * 3600);
            body.GetProperty("corrected").GetBoolean().ShouldBeTrue();
            body.GetProperty("manual").GetBoolean().ShouldBeTrue();
            body.GetProperty("version").GetString().ShouldBe("1");
        }

        using var stale = await ManualShifts.CorrectAsync(company.Admin, shift, "0", new { end = "2026-11-30T14:00", reason = "Again" }, cancellationToken);
        stale.StatusCode.ShouldBe(HttpStatusCode.PreconditionFailed);
        (await BrowserClient.ProblemCodeAsync(stale, cancellationToken)).ShouldBe("stale-version");
        var unversionedVoid = company.Admin.SendAsync(
            HttpMethod.Post,
            $"{ManualShifts.Path}/{shift}/void",
            new { reason = "Duplicate" },
            cancellationToken,
            idempotencyKey: Guid.NewGuid());
        (await ManualShifts.StatusOf(unversionedVoid)).ShouldBe(HttpStatusCode.PreconditionRequired);
    }

    [Fact]
    public async Task AManagerReachesTheirTeamAndThemselvesOnly()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var (kitchen, version) = await Teams.CreateAsync(company, "Kitchen", cancellationToken);
        var worker = (await HireAsync(company, "walt", kitchen, cancellationToken)).EmployeeId;
        var outsider = (await HireAsync(company, "otto", null, cancellationToken)).EmployeeId;
        var (manager, managerId) = await ManagerAsync(company, kitchen, version, cancellationToken);
        var employee = await People.ClockingEmployeeAsync(fixture, company, "eva", cancellationToken);

        (await ManualShifts.AddedAsync(manager, managerId, "2026-11-30T08:00", "2026-11-30T12:00", cancellationToken)).GetProperty("manual").GetBoolean().ShouldBeTrue();
        var workerShift = (await ManualShifts.AddedAsync(manager, worker, "2026-11-30T08:00", "2026-11-30T12:00", cancellationToken)).GetProperty("shiftId").GetGuid();
        var outsiderShift = (await ManualShifts.AddedAsync(company.Admin, outsider, "2026-11-30T08:00", "2026-11-30T12:00", cancellationToken)).GetProperty("shiftId").GetGuid();
        using (var other = await ManualShifts.AddAsync(manager, outsider, "2026-11-30T13:00", "2026-11-30T14:00", cancellationToken))
        {
            other.StatusCode.ShouldBe(HttpStatusCode.NotFound);
            (await BrowserClient.ProblemCodeAsync(other, cancellationToken)).ShouldBe("not-found");
        }

        (await ManualShifts.StatusOf(ManualShifts.CorrectAsync(manager, workerShift, "0", new { end = "2026-11-30T12:30", reason = "Late delivery" }, cancellationToken)))
            .ShouldBe(HttpStatusCode.OK);
        (await ManualShifts.StatusOf(ManualShifts.VoidAsync(manager, outsiderShift, "0", "Not my team", cancellationToken))).ShouldBe(HttpStatusCode.NotFound);
        (await ManualShifts.StatusOf(manager.GetAsync($"{ManualShifts.Path}/{workerShift}/history", cancellationToken))).ShouldBe(HttpStatusCode.OK);
        (await ManualShifts.StatusOf(manager.GetAsync($"{ManualShifts.Path}/{outsiderShift}/history", cancellationToken))).ShouldBe(HttpStatusCode.NotFound);
        (await ManualShifts.StatusOf(ManualShifts.AddAsync(employee.Browser, worker, "2026-11-30T13:00", "2026-11-30T14:00", cancellationToken)))
            .ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task OpenAndFlaggedShiftsAreCheckedInTheDatabase()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var clockedIn = (await HireAsync(company, "ines", null, cancellationToken)).EmployeeId;
        var forgot = (await HireAsync(company, "fred", null, cancellationToken)).EmployeeId;
        var start = ClockTime.External(DateTimeOffset.Parse("2026-11-20T08:00:00+01:00", CultureInfo.InvariantCulture), "time.now");
        var flagged = Shift.Open(new ShiftId(Guid.NewGuid()), company.Id, new EmployeeId(forgot), start);
        flagged.FlagMissingClockOut();
        await using (var writer = fixture.For(company.Id))
        {
            writer.AddRange(Shift.Open(new ShiftId(Guid.NewGuid()), company.Id, new EmployeeId(clockedIn), start), flagged);
            await writer.SaveChangesAsync(cancellationToken);
        }

        (await ManualShifts.CodeOf(ManualShifts.AddAsync(company.Admin, clockedIn, "2026-11-21T08:00", "2026-11-21T12:00", cancellationToken), cancellationToken))
            .ShouldBe("shift-overlaps");
        (await ManualShifts.StatusOf(ManualShifts.AddAsync(company.Admin, clockedIn, "2026-11-19T08:00", "2026-11-19T12:00", cancellationToken)))
            .ShouldBe(HttpStatusCode.Created);
        (await ManualShifts.StatusOf(ManualShifts.AddAsync(company.Admin, forgot, "2026-11-20T13:00", "2026-11-20T14:00", cancellationToken)))
            .ShouldBe(HttpStatusCode.Created);
        (await ManualShifts.CodeOf(ManualShifts.AddAsync(company.Admin, forgot, "2026-11-20T07:00", "2026-11-20T09:00", cancellationToken), cancellationToken))
            .ShouldBe("shift-overlaps");

        var earlier = new { start = "2026-11-20T07:30", reason = "Came in early" };
        (await ManualShifts.StatusOf(ManualShifts.CorrectAsync(company.Admin, flagged.Id.Value, "1", earlier, cancellationToken))).ShouldBe(HttpStatusCode.OK);
        var intoTheLaterShift = new { end = "2026-11-20T13:30", reason = "Left after the delivery" };
        (await ManualShifts.CodeOf(ManualShifts.CorrectAsync(company.Admin, flagged.Id.Value, "2", intoTheLaterShift, cancellationToken), cancellationToken))
            .ShouldBe("shift-overlaps");
    }

    [Fact]
    public async Task OverlappingShiftsAreRefused()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var worker = (await HireAsync(company, "olaf", null, cancellationToken)).EmployeeId;
        await ManualShifts.AddedAsync(company.Admin, worker, "2026-11-30T08:00", "2026-11-30T12:00", cancellationToken);
        await ManualShifts.AddedAsync(company.Admin, worker, "2026-11-30T12:00", "2026-11-30T13:00", cancellationToken);

        using var overlapping = await ManualShifts.AddAsync(company.Admin, worker, "2026-11-30T11:00", "2026-11-30T12:30", cancellationToken);

        overlapping.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await BrowserClient.ProblemCodeAsync(overlapping, cancellationToken)).ShouldBe("shift-overlaps");
    }

    private async Task<JsonElement> RefusedStartAsync(string start, CancellationToken cancellationToken)
    {
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var worker = (await HireAsync(company, "kim", null, cancellationToken)).EmployeeId;

        using var response = await ManualShifts.AddAsync(company.Admin, worker, start, "2026-11-30T08:00", cancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, await response.Content.ReadAsStringAsync(cancellationToken));
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        problem.GetProperty("errors").TryGetProperty("start", out _).ShouldBeTrue();
        return problem;
    }

    private static async Task<long> SecondsAsync(People.Company company, Guid employee, string start, string end, CancellationToken cancellationToken) =>
        (await ManualShifts.AddedAsync(company.Admin, employee, start, end, cancellationToken)).GetProperty("durationSeconds").GetInt64();

    private static async Task<Hired> HireAsync(People.Company company, string localName, Guid? teamId, CancellationToken cancellationToken)
    {
        using var response = await company.Admin.PostAsync(
            "/api/v1/employees",
            new { personnelNumber = $"C-{Guid.NewGuid():N}"[..14], displayName = $"Person {localName}", localName, teamId },
            cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(cancellationToken));
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        return new Hired(body.GetProperty("employeeId").GetGuid(), body.GetProperty("signInName").GetString()!, body.GetProperty("activationCode").GetString()!);
    }

    private async Task<(BrowserClient Browser, Guid EmployeeId)> ManagerAsync(People.Company company, Guid team, string version, CancellationToken cancellationToken)
    {
        var hired = await HireAsync(company, "mona", null, cancellationToken);
        using (var assigned = await Teams.SetManagersAsync(company, team, version, [hired.EmployeeId], cancellationToken))
        {
            assigned.StatusCode.ShouldBe(HttpStatusCode.OK, await assigned.Content.ReadAsStringAsync(cancellationToken));
        }

        var browser = fixture.NewBrowser();
        await browser.ActivateAsync(hired.SignInName, hired.Code, People.Password, cancellationToken);
        (await browser.SignInAsync(hired.SignInName, People.Password, cancellationToken)).ShouldBe(BrowserClient.EnrolMfa);
        await browser.EnrolAuthenticatorAsync(cancellationToken);
        return (browser, hired.EmployeeId);
    }

    private sealed record Hired(Guid EmployeeId, string SignInName, string Code);
}
