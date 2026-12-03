using System.Text;
using System.Text.Json;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Attendance.EndToEnd.Tests.Browser;

[Collection(SerialBrowser.Name)]
public sealed class PayrollFlowTests(AppHostFixture fixture, BrowserFixture browser)
{
    [Fact]
    public async Task PayrollSaysItIsASampleAndAnswersALockAReopenWithAReasonAndBothDownloads()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        await using var web = await AdminPages.SignInAsync(fixture, browser, company, WebPage.Phone, cancellationToken);
        await AdminPages.OpenTabAsync(web, "Lohn");
        await Expect(web.Heading("Lohn")).ToBeVisibleAsync();
        await Expect(web.Page.GetByText("Beispieldaten", new PageGetByTextOptions { Exact = true })).ToBeVisibleAsync();

        await web.Page.GotoAsync("/admin/payroll?date=2026-11-01");
        await Expect(web.Heading("November 2026")).ToBeVisibleAsync();
        await Expect(web.Page.GetByText("Offen", new PageGetByTextOptions { Exact = true })).ToBeVisibleAsync();
        await web.ScreenshotEveryLookAsync("admin-payroll");

        await web.Button("Monat sperren").ClickAsync();
        var confirm = web.Dialog("November 2026 sperren?");
        await confirm.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Monat sperren", Exact = true }).ClickAsync();
        await Expect(AdminPages.Notice(web)).ToHaveTextAsync(WebPage.Pattern(@"^Das Beispiel antwortete, November 2026 sei gesperrt\. Nichts wird gespeichert"));

        await web.Button("Monat öffnen").ClickAsync();
        var reopen = web.Dialog("November 2026 öffnen");
        var reason = reopen.GetByLabel(WebPage.Label("Begründung"));
        await reopen.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Monat öffnen", Exact = true }).ClickAsync();
        await Expect(reason).ToBeFocusedAsync();
        await Expect(reason).ToHaveAccessibleDescriptionAsync("Geben Sie eine Begründung mit höchstens 500 Zeichen auf einer Zeile ein.");
        await reason.FillAsync("Korrektur für Anna nachgetragen");
        await web.ScreenshotEveryLookAsync("admin-payroll-reopen", fullPage: false);
        var sent = await web.Page.RunAndWaitForRequestAsync(
            () => reopen.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Monat öffnen", Exact = true }).ClickAsync(),
            request => string.Equals(request.Method, "POST", StringComparison.Ordinal) && request.Url.EndsWith("/api/v1/months/2026-11/reopen", StringComparison.Ordinal));
        JsonElement.Parse(sent.PostData ?? "{}").GetProperty("reason").GetString().ShouldBe("Korrektur für Anna nachgetragen");
        await Expect(AdminPages.Notice(web)).ToHaveTextAsync("Das Beispiel antwortete, November 2026 sei offen. Nichts wird gespeichert.");

        var csv = await web.Page.RunAndWaitForDownloadAsync(() => web.Button("CSV herunterladen").ClickAsync());
        csv.SuggestedFilename.ShouldBe("payroll-sample-2026-11.csv");
        var csvBytes = await File.ReadAllBytesAsync(await csv.PathAsync(), cancellationToken);
        csvBytes.Take(3).ShouldBe([0xEF, 0xBB, 0xBF]);
        Encoding.UTF8.GetString(csvBytes, 3, csvBytes.Length - 3).Split("\r\n")[0]
            .ShouldBe("kind,personnelNumber,displayName,date,start,end,hours,flags");
        var xlsx = await web.Page.RunAndWaitForDownloadAsync(() => web.Button("Excel herunterladen").ClickAsync());
        xlsx.SuggestedFilename.ShouldBe("payroll-sample-2026-11.xlsx");
        (await File.ReadAllBytesAsync(await xlsx.PathAsync(), cancellationToken)).Take(2).ShouldBe("PK"u8.ToArray());
        await web.ShouldBeCleanAsync();
    }
}
