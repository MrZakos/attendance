using System.Net;
using System.Text.Json;
using Attendance.Domain.Shifts;

namespace Attendance.EndToEnd.Tests;

[Collection(SerialClocking.Name)]
public sealed class ClockTimeTests
{
    private const string Settings = "/api/v1/company/settings";
    private readonly AppHostFixture _fixture;

    public ClockTimeTests(AppHostFixture fixture)
    {
        _fixture = fixture;
        fixture.TimeSources.Reset();
    }

    [Fact]
    public async Task ASlowFirstProviderFallsBackToTheSecond()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var employee = await Clocking.NewEmployeeAsync(_fixture, "sam", cancellationToken);
        _fixture.TimeSources.Script(FakeTimeSources.TimeNow, delay: TimeSpan.FromSeconds(3));

        var shift = await Clocking.ClockNowAsync(employee, Clocking.In, HttpStatusCode.Created, cancellationToken);

        shift.GetProperty("clockIn").GetProperty("source").GetString().ShouldBe(FakeTimeSources.TimeFoo);
        (await _fixture.ClockEventsAsync(employee.SignInName, cancellationToken)).ShouldHaveSingleItem()[1].ShouldBe(FakeTimeSources.TimeFoo);
    }

    [Fact]
    public async Task AnAnswerThatBreaksTheZoneRulesFallsBackToTheSecondProvider()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var employee = await Clocking.NewEmployeeAsync(_fixture, "olga", cancellationToken);
        _fixture.TimeSources.Script(FakeTimeSources.TimeNow, local: FakeTimeSources.ZurichNow().ToOffset(TimeSpan.FromHours(5)));

        var shift = await Clocking.ClockNowAsync(employee, Clocking.In, HttpStatusCode.Created, cancellationToken);

        var start = shift.GetProperty("clockIn");
        start.GetProperty("source").GetString().ShouldBe(FakeTimeSources.TimeFoo);
        start.GetProperty("local").GetDateTimeOffset().Offset.ShouldBe(FakeTimeSources.ZurichNow().Offset);
    }

    [Fact]
    public async Task WithoutATimeSourceNothingIsWrittenAndTheSameKeyWorksLater()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(_fixture, cancellationToken);
        var employee = await People.ClockingEmployeeAsync(_fixture, company, "nora", cancellationToken);
        _fixture.TimeSources.Script(FakeTimeSources.TimeNow, status: 500);
        _fixture.TimeSources.Script(FakeTimeSources.TimeFoo, status: 500);
        var key = Guid.NewGuid();

        using (var refused = await employee.Browser.ClockAsync(Clocking.In, key, cancellationToken))
        {
            refused.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
            (await BrowserClient.ProblemCodeAsync(refused, cancellationToken)).ShouldBe("time-source-unavailable");
            refused.Headers.RetryAfter!.Delta.ShouldBe(TimeSpan.FromSeconds(5));
        }

        (await _fixture.ShiftsAsync(employee.SignInName, cancellationToken)).ShouldBeEmpty();
        var attempt = (string)(await _fixture.AuditAsync(company.Id, "clock.refused", cancellationToken)).ShouldHaveSingleItem()[0];
        attempt.ShouldContain("\"AttendanceTime\":false");
        attempt.ShouldContain("HTTP 500");
        _fixture.TimeSources.Reset();

        using var retried = await employee.Browser.ClockAsync(Clocking.In, key, cancellationToken);

        retried.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Theory]
    [InlineData("2026-03-29T01:30:00+01:00", "2026-03-29T03:30:00+02:00", 3600)]
    [InlineData("2026-10-25T01:30:00+02:00", "2026-10-25T02:30:00+01:00", 7200)]
    [InlineData("2027-03-28T01:30:00+01:00", "2027-03-28T03:30:00+02:00", 3600)]
    [InlineData("2027-10-31T02:10:00+02:00", "2027-10-31T02:20:00+01:00", 4200)]
    public async Task ShiftsAcrossAClockChangeCountTheTimeActuallyWorked(string clockIn, string clockOut, long seconds)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var employee = await Clocking.NewEmployeeAsync(_fixture, "dora", cancellationToken);

        var opened = await _fixture.ClockAtAsync(employee, Clocking.In, clockIn, HttpStatusCode.Created, cancellationToken);
        var closed = await _fixture.ClockAtAsync(employee, Clocking.Out, clockOut, HttpStatusCode.OK, cancellationToken);

        var start = opened.GetProperty("clockIn").GetProperty("local").GetDateTimeOffset();
        start.ShouldBe(Clocking.At(clockIn));
        start.Offset.ShouldBe(Clocking.At(clockIn).Offset);
        closed.GetProperty("clockOut").GetProperty("local").GetDateTimeOffset().Offset.ShouldBe(Clocking.At(clockOut).Offset);
        closed.GetProperty("durationSeconds").GetInt64().ShouldBe(seconds);
        closed.GetProperty("workDate").GetString().ShouldBe(clockIn[..10]);
    }

    [Fact]
    public async Task AnAnswerInsideTheSkippedHourIsRejected()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var employee = await Clocking.NewEmployeeAsync(_fixture, "ivo", cancellationToken);
        _fixture.TimeSources.Answer(Clocking.At("2026-03-29T02:30:00+01:00"));

        using var refused = await employee.Browser.ClockAsync(Clocking.In, Guid.NewGuid(), cancellationToken);

        refused.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        (await _fixture.ShiftsAsync(employee.SignInName, cancellationToken)).ShouldBeEmpty();
    }

    [Fact]
    public async Task StatusAndTimesheetFollowTheShifts()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var employee = await Clocking.NewEmployeeAsync(_fixture, "tom", cancellationToken);
        await _fixture.ClockAtAsync(employee, Clocking.In, "2026-11-30T08:00:00+01:00", HttpStatusCode.Created, cancellationToken);
        await _fixture.ClockAtAsync(employee, Clocking.Out, "2026-11-30T12:00:30.9+01:00", HttpStatusCode.OK, cancellationToken);
        await _fixture.ClockAtAsync(employee, Clocking.In, "2026-11-30T13:00:00+01:00", HttpStatusCode.Created, cancellationToken);
        await _fixture.ClockAtAsync(employee, Clocking.Out, "2026-11-30T17:00:00+01:00", HttpStatusCode.OK, cancellationToken);
        await _fixture.ClockAtAsync(employee, Clocking.In, "2026-12-02T09:00:00+01:00", HttpStatusCode.Created, cancellationToken);
        await _fixture.ClockAtAsync(employee, Clocking.In, "2026-12-03T09:00:00+01:00", HttpStatusCode.Created, cancellationToken);

        var status = await employee.Browser.ReadAsync(Clocking.Status, cancellationToken);

        status.GetProperty("state").GetString().ShouldBe("In");
        status.GetProperty("since").GetDateTimeOffset().ShouldBe(Clocking.At("2026-12-03T09:00:00+01:00"));
        var flagged = status.GetProperty("flaggedShifts").EnumerateArray().ShouldHaveSingleItem();
        flagged.GetProperty("status").GetString().ShouldBe("MissingClockOut");
        flagged.GetProperty("workDate").GetString().ShouldBe("2026-12-02");

        await _fixture.ClockAtAsync(employee, Clocking.Out, "2026-12-03T17:00:00+01:00", HttpStatusCode.OK, cancellationToken);
        var week = await employee.Browser.ReadAsync("/api/v1/me/timesheet?from=2026-11-30&to=2026-12-06", cancellationToken);

        var days = week.GetProperty("days").EnumerateArray().ToList();
        days.Count.ShouldBe(7);
        days[0].GetProperty("shifts").GetArrayLength().ShouldBe(2);
        days[0].GetProperty("totalSeconds").GetInt64().ShouldBe(28830);
        days[2].GetProperty("shifts")[0].GetProperty("durationSeconds").ValueKind.ShouldBe(JsonValueKind.Null);
        days[2].GetProperty("totalSeconds").GetInt64().ShouldBe(0);
        days[3].GetProperty("totalSeconds").GetInt64().ShouldBe(28800);
        week.GetProperty("totalSeconds").GetInt64().ShouldBe(57630);
        week.GetProperty("timeZone").GetString().ShouldBe(Companies.Zurich);
        var day = await employee.Browser.ReadAsync("/api/v1/me/timesheet?from=2026-12-03&to=2026-12-03", cancellationToken);
        day.GetProperty("days").GetArrayLength().ShouldBe(1);
        day.GetProperty("totalSeconds").GetInt64().ShouldBe(28800);
        var month = await employee.Browser.ReadAsync("/api/v1/me/timesheet?from=2026-11-01&to=2026-11-30", cancellationToken);
        month.GetProperty("days").GetArrayLength().ShouldBe(30);
        month.GetProperty("totalSeconds").GetInt64().ShouldBe(28830);
        (await employee.Browser.ReadAsync("/api/v1/me/timesheet?from=2026-12-01&to=2026-12-31", cancellationToken)).GetProperty("days").GetArrayLength().ShouldBe(31);
        foreach (var range in new[] { "from=2026-12-01&to=2027-01-01", "from=2026-12-07&to=2026-12-01", "from=yesterday&to=2026-12-01" })
        {
            using var rejected = await employee.Browser.GetAsync($"/api/v1/me/timesheet?{range}", cancellationToken);
            rejected.StatusCode.ShouldBe(HttpStatusCode.BadRequest, range);
            (await BrowserClient.ProblemCodeAsync(rejected, cancellationToken)).ShouldBe("invalid-request");
        }
    }

    [Fact]
    public async Task AnOpenShiftThatStartsBeforeAClosedOneStillCloses()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var employee = await Clocking.NewEmployeeAsync(_fixture, "zoe", cancellationToken);
        await _fixture.ClockAtAsync(employee, Clocking.In, "2026-11-30T08:00:10+01:00", HttpStatusCode.Created, cancellationToken);
        await _fixture.ClockAtAsync(employee, Clocking.Out, "2026-11-30T08:00:12+01:00", HttpStatusCode.OK, cancellationToken);
        await _fixture.ClockAtAsync(employee, Clocking.In, "2026-11-30T08:00:05+01:00", HttpStatusCode.Created, cancellationToken);

        var closed = await _fixture.ClockAtAsync(employee, Clocking.Out, "2026-11-30T16:00:05+01:00", HttpStatusCode.OK, cancellationToken);

        closed.GetProperty("durationSeconds").GetInt64().ShouldBe(8 * 3600);
    }

    [Fact]
    public async Task ALowerLimitAppliesToTheNextClockAction()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(_fixture, cancellationToken);
        var employee = await People.ClockingEmployeeAsync(_fixture, company, "vera", cancellationToken);
        await _fixture.ClockAtAsync(employee, Clocking.In, "2026-11-30T08:00:00+01:00", HttpStatusCode.Created, cancellationToken);
        using (var read = await company.Admin.GetAsync(Settings, cancellationToken))
        using (var lowered = await company.Admin.SendAsync(HttpMethod.Patch, Settings, new { missingClockOutLimitHours = 2 }, cancellationToken, ifMatch: read.Headers.ETag!.Tag))
        {
            lowered.StatusCode.ShouldBe(HttpStatusCode.OK, await lowered.Content.ReadAsStringAsync(cancellationToken));
        }

        _fixture.TimeSources.Answer(Clocking.At("2026-11-30T11:00:00+01:00"));
        using var refused = await employee.Browser.ClockAsync(Clocking.Out, Guid.NewGuid(), cancellationToken);

        refused.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await BrowserClient.ProblemCodeAsync(refused, cancellationToken)).ShouldBe("clock-out-past-limit");
    }

    [Fact]
    public async Task AClockOutPastTheLimitIsRefusedAndLeavesTheShiftFlagged()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(_fixture, cancellationToken);
        var employee = await People.ClockingEmployeeAsync(_fixture, company, "lena", cancellationToken);
        await _fixture.ClockAtAsync(employee, Clocking.In, "2026-11-30T08:00:00+01:00", HttpStatusCode.Created, cancellationToken);
        _fixture.TimeSources.Answer(Clocking.At("2026-11-30T23:00:00+01:00"));
        var key = Guid.NewGuid();

        using var refused = await employee.Browser.ClockAsync(Clocking.Out, key, cancellationToken);
        using var replayed = await employee.Browser.ClockAsync(Clocking.Out, key, cancellationToken);

        refused.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        refused.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
        (await BrowserClient.ProblemCodeAsync(refused, cancellationToken)).ShouldBe("clock-out-past-limit");
        replayed.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await replayed.Content.ReadAsByteArrayAsync(cancellationToken)).ShouldBe(await refused.Content.ReadAsByteArrayAsync(cancellationToken));
        (await _fixture.ShiftsAsync(employee.SignInName, cancellationToken)).ShouldHaveSingleItem()[0].ShouldBe((byte)ShiftStatus.MissingClockOut);
        (await _fixture.ClockEventsAsync(employee.SignInName, cancellationToken)).Count.ShouldBe(1);
        (await _fixture.AuditAsync(company.Id, "clock.out-refused", cancellationToken)).ShouldHaveSingleItem();
        var status = await employee.Browser.ReadAsync(Clocking.Status, cancellationToken);
        status.GetProperty("state").GetString().ShouldBe("Out");
        status.GetProperty("flaggedShifts").GetArrayLength().ShouldBe(1);

        using (var again = await employee.Browser.ClockAsync(Clocking.Out, Guid.NewGuid(), cancellationToken))
        {
            again.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            (await BrowserClient.ProblemCodeAsync(again, cancellationToken)).ShouldBe("clock-out-past-limit");
        }

        await _fixture.ClockAtAsync(employee, Clocking.In, "2026-12-01T08:00:00+01:00", HttpStatusCode.Created, cancellationToken);
        (await _fixture.ShiftsAsync(employee.SignInName, cancellationToken)).Select(row => (byte)row[0])
            .ShouldBe([(byte)ShiftStatus.MissingClockOut, (byte)ShiftStatus.Open]);
    }
}
