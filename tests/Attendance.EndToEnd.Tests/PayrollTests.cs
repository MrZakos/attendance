using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Data.SqlClient;

namespace Attendance.EndToEnd.Tests;

public sealed class PayrollTests(AppHostFixture fixture)
{
    private const string Months = "/api/v1/months";
    private const string XlsxType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    [Fact]
    public async Task EveryMonthStaysOpenWhateverTheSamplesAnswerAndNothingIsAudited()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var auditsBefore = await AuditCountAsync(company, cancellationToken);

        var listed = await JsonAsync(company.Admin.GetAsync($"{Months}?year=2026", cancellationToken), HttpStatusCode.OK, cancellationToken);
        var locked = await JsonAsync(company.Admin.PostAsync($"{Months}/2026-11/lock", null, cancellationToken), HttpStatusCode.OK, cancellationToken);
        await JsonAsync(company.Admin.PostAsync($"{Months}/2026-11/reopen", new { reason = "A late correction" }, cancellationToken), HttpStatusCode.OK, cancellationToken);
        (await ManualShifts.StatusOf(company.Admin.GetAsync($"{Months}/2026-11/export?format=csv", cancellationToken))).ShouldBe(HttpStatusCode.OK);
        (await ManualShifts.StatusOf(company.Admin.GetAsync($"{Months}/2026-11/export?format=xlsx", cancellationToken))).ShouldBe(HttpStatusCode.OK);
        var listedAgain = await JsonAsync(company.Admin.GetAsync($"{Months}?year=2026", cancellationToken), HttpStatusCode.OK, cancellationToken);

        listed.EnumerateArray().Select(month => month.GetProperty("month").GetString())
            .ShouldBe(Enumerable.Range(1, 12).Select(month => string.Create(CultureInfo.InvariantCulture, $"2026-{month:00}")));
        locked.GetProperty("month").GetString().ShouldBe("2026-11");
        locked.GetProperty("status").GetString().ShouldBe("Locked");
        foreach (var month in listed.EnumerateArray().Concat(listedAgain.EnumerateArray()))
        {
            month.GetProperty("status").GetString().ShouldBe("Open");
        }

        (await AuditCountAsync(company, cancellationToken)).ShouldBe(auditsBefore);
    }

    [Fact]
    public async Task AReopenNeedsAReasonOnOneLine()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        const string Reopen = $"{Months}/2026-10/reopen";

        foreach (var reason in new[] { null, " ", "late\nfix", new string('a', 501) })
        {
            await RefusedAsync(company.Admin.PostAsync(Reopen, new { reason }, cancellationToken), "reason", cancellationToken);
        }

        var reopened = await JsonAsync(company.Admin.PostAsync(Reopen, new { reason = "A late correction" }, cancellationToken), HttpStatusCode.OK, cancellationToken);

        reopened.GetProperty("month").GetString().ShouldBe("2026-10");
        reopened.GetProperty("status").GetString().ShouldBe("Open");
    }

    [Fact]
    public async Task TheExportIsASampleFileInEitherFormat()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);

        using var csv = await company.Admin.GetAsync($"{Months}/2026-11/export?format=csv", cancellationToken);
        using var xlsx = await company.Admin.GetAsync($"{Months}/2026-11/export?format=xlsx", cancellationToken);

        csv.StatusCode.ShouldBe(HttpStatusCode.OK);
        csv.Content.Headers.ContentType!.ToString().ShouldBe("text/csv; charset=utf-8");
        FileNameOf(csv).ShouldBe("payroll-sample-2026-11.csv");
        var csvBytes = await csv.Content.ReadAsByteArrayAsync(cancellationToken);
        csvBytes.Take(3).ShouldBe([0xEF, 0xBB, 0xBF]);
        Encoding.UTF8.GetString(csvBytes, 3, csvBytes.Length - 3).Split("\r\n")[1]
            .ShouldBe("shift,SAMPLE-001,Anna Muster,2026-11-02,08:00,12:00,4.00,");
        xlsx.StatusCode.ShouldBe(HttpStatusCode.OK);
        xlsx.Content.Headers.ContentType!.MediaType.ShouldBe(XlsxType);
        FileNameOf(xlsx).ShouldBe("payroll-sample-2026-11.xlsx");
        (await xlsx.Content.ReadAsByteArrayAsync(cancellationToken)).Take(2).ShouldBe("PK"u8.ToArray());
    }

    [Fact]
    public async Task OnlyAdminsReachPayrollAndBadValuesAreRefused()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var (kitchen, version) = await Teams.CreateAsync(company, "Kitchen", cancellationToken);
        var (manager, _) = await Crew.ManagerAsync(fixture, company, kitchen, version, cancellationToken);
        using var employee = await Crew.SignedInAsync(fixture, await Crew.HireAsync(company, "ben", kitchen, cancellationToken), cancellationToken);

        foreach (var browser in new[] { manager, employee })
        {
            (await ManualShifts.StatusOf(browser.GetAsync($"{Months}?year=2026", cancellationToken))).ShouldBe(HttpStatusCode.Forbidden);
            (await ManualShifts.StatusOf(browser.PostAsync($"{Months}/2026-11/lock", null, cancellationToken))).ShouldBe(HttpStatusCode.Forbidden);
            (await ManualShifts.StatusOf(browser.PostAsync($"{Months}/2026-11/reopen", new { reason = "fix" }, cancellationToken))).ShouldBe(HttpStatusCode.Forbidden);
            (await ManualShifts.StatusOf(browser.GetAsync($"{Months}/2026-11/export?format=csv", cancellationToken))).ShouldBe(HttpStatusCode.Forbidden);
        }

        await RefusedAsync(company.Admin.GetAsync($"{Months}?year=1999", cancellationToken), "year", cancellationToken);
        await RefusedAsync(company.Admin.GetAsync($"{Months}?year=3000", cancellationToken), "year", cancellationToken);
        await RefusedAsync(company.Admin.PostAsync($"{Months}/2026-13/lock", null, cancellationToken), "month", cancellationToken);
        await RefusedAsync(company.Admin.PostAsync($"{Months}/2026-1/reopen", new { reason = "fix" }, cancellationToken), "month", cancellationToken);
        await RefusedAsync(company.Admin.GetAsync($"{Months}/1999-12/export?format=csv", cancellationToken), "month", cancellationToken);
        await RefusedAsync(company.Admin.GetAsync($"{Months}/2026-11/export?format=pdf", cancellationToken), "format", cancellationToken);
        await RefusedAsync(company.Admin.GetAsync($"{Months}/2026-11/export", cancellationToken), "format", cancellationToken);
        (await ManualShifts.StatusOf(company.Admin.GetAsync(Months, cancellationToken))).ShouldBe(HttpStatusCode.BadRequest);
        (await ManualShifts.StatusOf(company.Admin.GetAsync($"{Months}?year=abc", cancellationToken))).ShouldBe(HttpStatusCode.BadRequest);
    }

    private static async Task<JsonElement> JsonAsync(Task<HttpResponseMessage> sending, HttpStatusCode expected, CancellationToken cancellationToken)
    {
        using var response = await sending;
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.ShouldBe(expected, body);
        using var document = JsonDocument.Parse(body);
        return document.RootElement.Clone();
    }

    private static async Task RefusedAsync(Task<HttpResponseMessage> sending, string field, CancellationToken cancellationToken)
    {
        var problem = await JsonAsync(sending, HttpStatusCode.BadRequest, cancellationToken);

        problem.GetProperty("code").GetString().ShouldBe("invalid-request");
        problem.GetProperty("errors").TryGetProperty(field, out _).ShouldBeTrue(field);
    }

    private static string? FileNameOf(HttpResponseMessage response) => response.Content.Headers.ContentDisposition?.FileName?.Trim('"');

    private async Task<int> AuditCountAsync(People.Company company, CancellationToken cancellationToken) =>
        (int)(await fixture.QueryAsync(
            "SELECT COUNT(*) FROM [AuditEvents] WHERE [TenantId] = @company;",
            cancellationToken,
            new SqlParameter("@company", company.Id.Value)))[0][0];
}
