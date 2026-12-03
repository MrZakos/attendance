using System.Globalization;
using System.Net;
using System.Text.Json;
using Attendance.Domain.Identity;
using Attendance.Domain.Shifts;
using Attendance.Domain.Time;

namespace Attendance.EndToEnd.Tests;

internal static class Crew
{
    public static Task<Hired> HireAsync(People.Company company, string localName, Guid? teamId, CancellationToken cancellationToken) =>
        HireAsync(company, localName, teamId, $"Person {localName}", $"C-{Guid.NewGuid():N}"[..14], cancellationToken);

    public static async Task<Hired> HireAsync(
        People.Company company,
        string localName,
        Guid? teamId,
        string displayName,
        string personnelNumber,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(company);

        using var response = await company.Admin.PostAsync(
            "/api/v1/employees",
            new { personnelNumber, displayName, localName, teamId },
            cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(cancellationToken));
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        return new Hired(body.GetProperty("employeeId").GetGuid(), body.GetProperty("signInName").GetString()!, body.GetProperty("activationCode").GetString()!);
    }

    public static async Task<BrowserClient> SignedInAsync(AppHostFixture fixture, Hired hired, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fixture);
        ArgumentNullException.ThrowIfNull(hired);

        var browser = fixture.NewBrowser();
        await browser.ActivateAsync(hired.SignInName, hired.Code, People.Password, cancellationToken);
        (await browser.SignInAsync(hired.SignInName, People.Password, cancellationToken)).ShouldBe(BrowserClient.SignedIn);
        return browser;
    }

    public static async Task<(BrowserClient Browser, Guid EmployeeId)> ManagerAsync(
        AppHostFixture fixture,
        People.Company company,
        Guid team,
        string version,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fixture);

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

    public static Shift Open(People.Company company, Guid employee, string start, Guid? id = null)
    {
        ArgumentNullException.ThrowIfNull(company);

        return Shift.Open(
            new ShiftId(id ?? Guid.NewGuid()),
            company.Id,
            new EmployeeId(employee),
            ClockTime.External(DateTimeOffset.Parse(start, CultureInfo.InvariantCulture), "time.now"));
    }

    public static Shift Closed(People.Company company, Guid employee, string start, string end)
    {
        var shift = Open(company, employee, start);
        shift.Close(ClockTime.External(DateTimeOffset.Parse(end, CultureInfo.InvariantCulture), "time.now"), TimeSpan.FromHours(16))
            .ShouldBeOfType<ShiftClosed>();
        return shift;
    }

    public static Shift Flagged(People.Company company, Guid employee, string start)
    {
        var shift = Open(company, employee, start);
        shift.FlagMissingClockOut();
        return shift;
    }

    public static async Task InsertAsync(AppHostFixture fixture, People.Company company, IReadOnlyList<Shift> shifts, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fixture);
        ArgumentNullException.ThrowIfNull(company);

        await using var writer = fixture.For(company.Id);
        writer.AddRange(shifts);
        await writer.SaveChangesAsync(cancellationToken);
    }

    internal sealed record Hired(Guid EmployeeId, string SignInName, string Code);
}
