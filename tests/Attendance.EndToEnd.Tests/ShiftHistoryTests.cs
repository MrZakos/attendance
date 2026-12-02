using System.Globalization;
using System.Net;
using System.Text.Json;

namespace Attendance.EndToEnd.Tests;

[Collection(SerialClocking.Name)]
public sealed class ShiftHistoryTests
{
    private readonly AppHostFixture _fixture;

    public ShiftHistoryTests(AppHostFixture fixture)
    {
        _fixture = fixture;
        fixture.TimeSources.Reset();
    }

    [Fact]
    public async Task TheEmployeeSeesEveryChangeAndAVoidedShiftStopsCounting()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(_fixture, cancellationToken);
        var worker = await People.ClockingEmployeeAsync(_fixture, company, "vera", cancellationToken);
        var (shift, started) = await ClockInAsync(worker, cancellationToken);

        string workDate;
        var hour = new { start = Local(started.AddHours(-1)), end = Local(started), reason = "Started at the door" };
        using (var corrected = await ManualShifts.CorrectAsync(company.Admin, shift, "0", hour, cancellationToken))
        {
            corrected.StatusCode.ShouldBe(HttpStatusCode.OK, await corrected.Content.ReadAsStringAsync(cancellationToken));
            corrected.Headers.ETag!.Tag.ShouldBe("\"1\"");
            var body = await corrected.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
            body.GetProperty("durationSeconds").GetInt64().ShouldBe(3600);
            workDate = body.GetProperty("workDate").GetString()!;
        }

        (await TotalSecondsAsync(worker, workDate, cancellationToken)).ShouldBe(3600);
        using (var voided = await ManualShifts.VoidAsync(company.Admin, shift, "1", "Clocked in by mistake", cancellationToken))
        {
            voided.StatusCode.ShouldBe(HttpStatusCode.OK, await voided.Content.ReadAsStringAsync(cancellationToken));
        }

        (await TotalSecondsAsync(worker, workDate, cancellationToken)).ShouldBe(0);
        using var history = await worker.Browser.GetAsync($"{ManualShifts.Path}/{shift}/history", cancellationToken);
        history.StatusCode.ShouldBe(HttpStatusCode.OK, await history.Content.ReadAsStringAsync(cancellationToken));
        history.Headers.ETag!.Tag.ShouldBe("\"2\"");
        var record = await history.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        record.GetProperty("shift").GetProperty("status").GetString().ShouldBe("Voided");
        record.GetProperty("punches").EnumerateArray().Select(punch => punch.GetProperty("kind").GetString()).ShouldBe(["In"]);
        var corrections = record.GetProperty("corrections").EnumerateArray().ToList();
        corrections.Select(correction => correction.GetProperty("kind").GetString()).ShouldBe(["Corrected", "Voided"]);
        corrections.Select(correction => correction.GetProperty("reason").GetString()).ShouldBe(["Started at the door", "Clocked in by mistake"]);
        corrections[0].GetProperty("actorName").GetString().ShouldBe("Company Admin");
        corrections[0].GetProperty("before").GetProperty("start").GetDateTimeOffset().ShouldBe(started);
    }

    [Fact]
    public async Task AVoidedOpenShiftLetsTheEmployeeClockInAgain()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(_fixture, cancellationToken);
        var worker = await People.ClockingEmployeeAsync(_fixture, company, "vito", cancellationToken);
        var (shift, _) = await ClockInAsync(worker, cancellationToken);

        (await ManualShifts.StatusOf(ManualShifts.VoidAsync(company.Admin, shift, "0", "Clocked in on the wrong phone", cancellationToken)))
            .ShouldBe(HttpStatusCode.OK);

        await ClockInAsync(worker, cancellationToken);
    }

    private static async Task<(Guid Shift, DateTimeOffset Started)> ClockInAsync(People.ClockingEmployee worker, CancellationToken cancellationToken)
    {
        using var clockIn = await worker.Browser.ClockAsync("clock-in", Guid.NewGuid(), cancellationToken);
        clockIn.StatusCode.ShouldBe(HttpStatusCode.Created, await clockIn.Content.ReadAsStringAsync(cancellationToken));
        var opened = await clockIn.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        return (opened.GetProperty("shiftId").GetGuid(), opened.GetProperty("clockIn").GetProperty("local").GetDateTimeOffset());
    }

    private static async Task<long> TotalSecondsAsync(People.ClockingEmployee worker, string day, CancellationToken cancellationToken)
    {
        using var timesheet = await worker.Browser.GetAsync($"/api/v1/me/timesheet?from={day}&to={day}", cancellationToken);
        timesheet.StatusCode.ShouldBe(HttpStatusCode.OK, await timesheet.Content.ReadAsStringAsync(cancellationToken));
        var sheet = await timesheet.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        sheet.GetProperty("days").EnumerateArray().SelectMany(entry => entry.GetProperty("shifts").EnumerateArray()).ShouldHaveSingleItem();
        return sheet.GetProperty("totalSeconds").GetInt64();
    }

    private static string Local(DateTimeOffset moment) => moment.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);
}
