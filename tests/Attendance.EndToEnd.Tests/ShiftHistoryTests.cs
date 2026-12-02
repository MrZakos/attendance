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
    public async Task TheEmployeeSeesEveryChangeToTheirShiftIncludingAVoid()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(_fixture, cancellationToken);
        var worker = await People.ClockingEmployeeAsync(_fixture, company, "vera", cancellationToken);
        using var clockIn = await worker.Browser.ClockAsync("clock-in", Guid.NewGuid(), cancellationToken);
        clockIn.StatusCode.ShouldBe(HttpStatusCode.Created, await clockIn.Content.ReadAsStringAsync(cancellationToken));
        var opened = await clockIn.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        var shift = opened.GetProperty("shiftId").GetGuid();
        var started = opened.GetProperty("clockIn").GetProperty("local").GetDateTimeOffset();
        var earlier = started.AddHours(-1).ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);

        string workDate;
        using (var corrected = await ManualShifts.CorrectAsync(company.Admin, shift, "0", new { start = earlier, reason = "Started at the door" }, cancellationToken))
        {
            corrected.StatusCode.ShouldBe(HttpStatusCode.OK, await corrected.Content.ReadAsStringAsync(cancellationToken));
            workDate = (await corrected.Content.ReadFromJsonAsync<JsonElement>(cancellationToken)).GetProperty("workDate").GetString()!;
        }

        using (var voided = await ManualShifts.VoidAsync(company.Admin, shift, "Clocked in by mistake", cancellationToken))
        {
            voided.StatusCode.ShouldBe(HttpStatusCode.OK, await voided.Content.ReadAsStringAsync(cancellationToken));
        }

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

        using var timesheet = await worker.Browser.GetAsync($"/api/v1/me/timesheet?from={workDate}&to={workDate}", cancellationToken);
        timesheet.StatusCode.ShouldBe(HttpStatusCode.OK, await timesheet.Content.ReadAsStringAsync(cancellationToken));
        var sheet = await timesheet.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        sheet.GetProperty("totalSeconds").GetInt64().ShouldBe(0);
        sheet.GetProperty("days").EnumerateArray().SelectMany(day => day.GetProperty("shifts").EnumerateArray())
            .ShouldHaveSingleItem().GetProperty("status").GetString().ShouldBe("Voided");
    }
}
