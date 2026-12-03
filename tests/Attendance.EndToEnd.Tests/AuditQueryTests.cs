using System.Globalization;
using System.Net;
using System.Text.Json;
using Attendance.Domain.Audit;
using Attendance.Domain.Identity;

namespace Attendance.EndToEnd.Tests;

public sealed class AuditQueryTests(AppHostFixture fixture)
{
    private const string Path = "/api/v1/audit-events";

    [Fact]
    public async Task AnAdminPagesThroughTheCompanysEventsNewestFirst()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var created = new List<string>();
        foreach (var name in new[] { "Kitchen", "Bar", "Hall" })
        {
            created.Add(Team((await Teams.CreateAsync(company, name, cancellationToken)).Id));
        }

        var teamsCreated = await Pages.AllAsync(company.Admin, $"{Path}?{Days()}&action=team.created&limit=1", cancellationToken);
        var everything = await Pages.FirstAsync(company.Admin, $"{Path}?{Days()}", cancellationToken);

        teamsCreated.Select(EntityOf).ShouldBe(created.AsEnumerable().Reverse());
        teamsCreated.Select(item => item.GetProperty("data").GetProperty("Name").GetString()).ShouldBe(["Hall", "Bar", "Kitchen"]);
        teamsCreated.Select(IdOf).Distinct().Count().ShouldBe(3);
        everything.Select(AtOf).ShouldBe(everything.Select(AtOf).OrderDescending());
        everything.ShouldContain(item => ActionOf(item) == "auth.activated");
        everything.ShouldContain(item => ActionOf(item) == "auth.signed-in-to-enrol");
        everything.Where(item => string.Equals(ActionOf(item), "team.created", StringComparison.Ordinal)).Select(IdOf).ShouldBe(teamsCreated.Select(IdOf));
        teamsCreated.ShouldAllBe(item => item.GetProperty("actorName").GetString() == "Company Admin");
        var byTheOperator = everything.Where(item => item.GetProperty("actor").GetString()!.StartsWith("operator:", StringComparison.Ordinal)).ToList();
        byTheOperator.ShouldNotBeEmpty();
        byTheOperator.ShouldAllBe(item => item.GetProperty("actorName").ValueKind == JsonValueKind.Null);
    }

    [Fact]
    public async Task PagesFollowTimeThenIdEvenWhenIdsRunAgainstTime()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var now = DateTimeOffset.UtcNow;
        var earlier = new DateTimeOffset(now.Ticks - (now.Ticks % TimeSpan.TicksPerSecond), TimeSpan.Zero).AddMinutes(-31);
        var later = earlier.AddMinutes(1);
        var seed = Guid.NewGuid();
        await using (var writer = fixture.For(company.Id))
        {
            writer.AddRange(
                Probe(company, later, Ranked(seed, 1), "a"),
                Probe(company, later, Ranked(seed, 3), "b"),
                Probe(company, later, Ranked(seed, 2), "c"),
                Probe(company, earlier, Ranked(seed, 9), "d"),
                Probe(company, earlier, Ranked(seed, 5), "e"));
            await writer.SaveChangesAsync(cancellationToken);
        }

        foreach (var limit in new[] { 1, 2, 5 })
        {
            var pages = await Pages.AllAsync(company.Admin, $"{Path}?{Days()}&action=probe.order&limit={limit}", cancellationToken);

            pages.Select(EntityOf).ShouldBe(["Probe/b", "Probe/c", "Probe/a", "Probe/d", "Probe/e"], $"limit {limit}");
        }
    }

    [Fact]
    public async Task AnActorFilterAndAnotherCompanyKeepToTheirOwnEvents()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var other = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var (kitchen, _) = await Teams.CreateAsync(company, "Kitchen", cancellationToken);
        var (bar, _) = await Teams.CreateAsync(other, "Bar", cancellationToken);
        var anna = await Crew.HireAsync(company, "anna", kitchen, cancellationToken);
        using var annasBrowser = await Crew.SignedInAsync(fixture, anna, cancellationToken);

        var signIns = await Pages.FirstAsync(company.Admin, $"{Path}?{Days()}&action=auth.signed-in", cancellationToken);
        var actor = signIns.Single(item => string.Equals(item.GetProperty("data").GetProperty("SignInName").GetString(), anna.SignInName, StringComparison.OrdinalIgnoreCase))
            .GetProperty("actor").GetString()!;
        var annas = await Pages.FirstAsync(company.Admin, $"{Path}?{Days()}&actor={Uri.EscapeDataString(actor)}", cancellationToken);

        annas.Select(ActionOf).Order(StringComparer.Ordinal).ShouldBe(["auth.activated", "auth.signed-in"]);
        annas.ShouldAllBe(item => item.GetProperty("actor").GetString() == actor);
        annas.ShouldAllBe(item => item.GetProperty("actorName").GetString() == "Person anna");
        (await Pages.FirstAsync(company.Admin, $"{Path}?{Days()}&action=team.created", cancellationToken)).Select(EntityOf).ShouldBe([Team(kitchen)]);
        (await Pages.FirstAsync(other.Admin, $"{Path}?{Days()}&action=team.created", cancellationToken)).Select(EntityOf).ShouldBe([Team(bar)]);
        (await Pages.FirstAsync(other.Admin, $"{Path}?{Days()}&actor={Uri.EscapeDataString(actor)}", cancellationToken)).ShouldBeEmpty();
    }

    [Fact]
    public async Task OnlyAdminsReadTheLogAndBadQueriesAreRefused()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var (kitchen, version) = await Teams.CreateAsync(company, "Kitchen", cancellationToken);
        var (manager, _) = await Crew.ManagerAsync(fixture, company, kitchen, version, cancellationToken);
        using var employee = await Crew.SignedInAsync(fixture, await Crew.HireAsync(company, "ben", kitchen, cancellationToken), cancellationToken);

        (await ManualShifts.StatusOf(manager.GetAsync($"{Path}?{Days()}", cancellationToken))).ShouldBe(HttpStatusCode.Forbidden);
        (await ManualShifts.StatusOf(employee.GetAsync($"{Path}?{Days()}", cancellationToken))).ShouldBe(HttpStatusCode.Forbidden);
        foreach (var bad in new[] { "after=x_y", "limit=0", "limit=101", $"action={new string('a', 101)}" })
        {
            (await ManualShifts.StatusOf(company.Admin.GetAsync($"{Path}?{Days()}&{bad}", cancellationToken))).ShouldBe(HttpStatusCode.BadRequest, bad);
        }

        (await ManualShifts.StatusOf(company.Admin.GetAsync($"{Path}?from=2026-11-01&to=2026-12-02", cancellationToken))).ShouldBe(HttpStatusCode.BadRequest);
        (await ManualShifts.StatusOf(company.Admin.GetAsync(Path, cancellationToken))).ShouldBe(HttpStatusCode.BadRequest);
        (await ManualShifts.StatusOf(company.Admin.GetAsync($"{Path}?from=0001-01-01&to=0001-01-02", cancellationToken))).ShouldBe(HttpStatusCode.BadRequest);
        (await ManualShifts.StatusOf(company.Admin.GetAsync($"{Path}?from=9999-12-30&to=9999-12-31", cancellationToken))).ShouldBe(HttpStatusCode.BadRequest);
    }

    private static string Days()
    {
        var today = DateOnly.FromDateTime(FakeTimeSources.ZurichNow().DateTime);
        return string.Create(CultureInfo.InvariantCulture, $"from={today.AddDays(-1):yyyy-MM-dd}&to={today.AddDays(1):yyyy-MM-dd}");
    }

    private static AuditEvent Probe(People.Company company, DateTimeOffset at, Guid id, string name) =>
        new(new AuditEventId(id), company.Id, at, "system:probe", "probe.order", $"Probe/{name}", "{}", null);

    private static Guid Ranked(Guid seed, byte rank)
    {
        var bytes = seed.ToByteArray();
        bytes[10] = rank;
        return new Guid(bytes);
    }

    private static string Team(Guid id) => string.Create(CultureInfo.InvariantCulture, $"Team/{id:N}");

    private static string? EntityOf(JsonElement item) => item.GetProperty("entity").GetString();

    private static string? ActionOf(JsonElement item) => item.GetProperty("action").GetString();

    private static Guid IdOf(JsonElement item) => item.GetProperty("id").GetGuid();

    private static DateTimeOffset AtOf(JsonElement item) => item.GetProperty("at").GetDateTimeOffset();
}
