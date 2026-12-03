using System.Globalization;
using Attendance.Application.Accounts;
using Attendance.Application.Audit;
using Attendance.Application.Audit.ListAuditEvents;
using Attendance.Application.Paging;
using Attendance.Domain.Identity;

namespace Attendance.Application.Tests;

public sealed class AuditQueryTests
{
    private static readonly TenantId Company = new(Guid.NewGuid());
    private readonly FakeAuditReads _reads = new();
    private readonly FakeClockSettings _settings = new();
    private readonly FakeAccountDirectory _accounts = new();

    [Fact]
    public async Task AnAdminGetsAPageAndACursorToTheNext()
    {
        _reads.Rows.AddRange([Row("2026-11-03T10:00:00Z"), Row("2026-11-03T09:00:00Z"), Row("2026-11-02T09:00:00Z")]);

        var page = (await ListAsync(limit: 2)).ShouldBeOfType<AuditEventsListed>().Page;

        page.Items.ShouldBe(_reads.Rows.Take(2));
        TimeCursor.TryDecode(page.Next!, out var at, out var id).ShouldBeTrue();
        at.ShouldBe(_reads.Rows[1].At);
        id.ShouldBe(_reads.Rows[1].Id.Value);
        _reads.Filter!.Take.ShouldBe(3);
        _reads.Company.ShouldBe(Company);
    }

    [Fact]
    public async Task EachPersonIsNamedButOperatorsSystemJobsAndUnknownAccountsAreNot()
    {
        var mona = new UserId(Guid.NewGuid());
        var stranger = new UserId(Guid.NewGuid());
        _accounts.Accounts["mona@acme"] = new AccountCreated(mona, new IssuedActivationCode("code", DateTimeOffset.UnixEpoch));
        _accounts.DisplayNames[mona] = "Mona Meier";
        _reads.Rows.AddRange([
            Row("2026-11-03T10:00:00Z", AuditActors.User(mona)),
            Row("2026-11-03T09:00:00Z", AuditActors.Operator(mona)),
            Row("2026-11-03T08:00:00Z", AuditActors.System("missing-clock-out-sweep")),
            Row("2026-11-03T07:00:00Z", AuditActors.User(stranger)),
            Row("2026-11-03T06:00:00Z", AuditActors.User(mona)),
        ]);

        var page = (await ListAsync()).ShouldBeOfType<AuditEventsListed>().Page;

        page.Items.Select(item => item.ActorName).ShouldBe(["Mona Meier", null, null, null, "Mona Meier"]);
        page.Items.Select(item => item.Actor).ShouldBe(_reads.Rows.Select(row => row.Actor));
        _accounts.Descriptions.ShouldBe(1);
    }

    [Fact]
    public async Task TheLastPageHasNoCursor()
    {
        _reads.Rows.Add(Row("2026-11-03T10:00:00Z"));

        (await ListAsync(limit: 2)).ShouldBeOfType<AuditEventsListed>().Page.Next.ShouldBeNull();
    }

    [Fact]
    public async Task AFullLastPageHasNoCursor()
    {
        _reads.Rows.AddRange([Row("2026-11-03T10:00:00Z"), Row("2026-11-03T09:00:00Z")]);

        var page = (await ListAsync(limit: 2)).ShouldBeOfType<AuditEventsListed>().Page;

        page.Items.Count.ShouldBe(2);
        page.Next.ShouldBeNull();
    }

    [Fact]
    public async Task APageHoldsAHundredEventsByDefault()
    {
        (await ListAsync()).ShouldBeOfType<AuditEventsListed>();

        _reads.Filter!.Take.ShouldBe(ListAuditEventsHandler.DefaultLimit + 1);
        ListAuditEventsHandler.DefaultLimit.ShouldBe(100);
    }

    [Fact]
    public async Task TheDaysFollowTheCompanysOwnZone()
    {
        _settings.Settings = _settings.Settings with { TimeZoneId = "America/New_York" };

        (await ListAsync(from: "2026-11-01", to: "2026-11-01")).ShouldBeOfType<AuditEventsListed>();

        _reads.Filter!.From.ShouldBe(DateTimeOffset.Parse("2026-11-01T04:00:00Z", CultureInfo.InvariantCulture));
        _reads.Filter.Until.ShouldBe(DateTimeOffset.Parse("2026-11-02T05:00:00Z", CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task TheDatesCoverWholeDaysInTheCompanysZone()
    {
        (await ListAsync(from: "2026-10-25", to: "2026-10-25")).ShouldBeOfType<AuditEventsListed>();

        _reads.Filter!.From.ShouldBe(DateTimeOffset.Parse("2026-10-24T22:00:00Z", CultureInfo.InvariantCulture));
        _reads.Filter.Until.ShouldBe(DateTimeOffset.Parse("2026-10-25T23:00:00Z", CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task TheFiltersAndTheCursorReachTheQuery()
    {
        var after = new AuditCursor(DateTimeOffset.Parse("2026-11-03T09:00:00Z", CultureInfo.InvariantCulture), new AuditEventId(Guid.NewGuid()));

        (await ListAsync(actor: "user:abc", action: "team.created", after: TimeCursor.Encode(after.At, after.Event.Value))).ShouldBeOfType<AuditEventsListed>();

        _reads.Filter!.Actor.ShouldBe("user:abc");
        _reads.Filter.Action.ShouldBe("team.created");
        _reads.Filter.After.ShouldBe(after);
    }

    [Theory]
    [InlineData(100, "2026-11-01", "2026-12-01")]
    [InlineData(1, "2026-11-30", "2026-11-30")]
    [InlineData(10, "2000-01-01", "2000-01-31")]
    [InlineData(10, "2999-12-01", "2999-12-31")]
    public async Task TheLongestRangeAndTheLargestPageAreAccepted(int limit, string from, string to) =>
        (await ListAsync(limit: limit, from: from, to: to)).ShouldBeOfType<AuditEventsListed>();

    [Theory]
    [InlineData(0, "2026-11-01", "2026-11-30", null, null, null, "limit")]
    [InlineData(101, "2026-11-01", "2026-11-30", null, null, null, "limit")]
    [InlineData(10, "2026-11-30", "2026-11-01", null, null, null, "to")]
    [InlineData(10, "2026-11-01", "2026-12-02", null, null, null, "to")]
    [InlineData(10, "1999-12-31", "2000-01-02", null, null, null, "from")]
    [InlineData(10, "0001-01-01", "0001-01-02", null, null, null, "from")]
    [InlineData(10, "2999-12-31", "3000-01-01", null, null, null, "to")]
    [InlineData(10, "9999-12-30", "9999-12-31", null, null, null, "to")]
    [InlineData(10, "2026-11-01", "2026-11-30", "", null, null, "actor")]
    [InlineData(10, "2026-11-01", "2026-11-30", null, "", null, "action")]
    [InlineData(10, "2026-11-01", "2026-11-30", null, null, "x_y", "after")]
    [InlineData(10, "2026-11-01", "2026-11-30", null, null, "12_notaguid", "after")]
    [InlineData(10, "2026-11-01", "2026-11-30", null, null, "-5_00000000000000000000000000000000", "after")]
    [InlineData(10, "2026-11-01", "2026-11-30", null, null, "3155378976000000000_00000000000000000000000000000000", "after")]
    public async Task PagesRangesFiltersAndCursorsAreChecked(int limit, string from, string to, string? actor, string? action, string? after, string field) =>
        (await ListAsync(limit: limit, from: from, to: to, actor: actor, action: action, after: after)).ShouldBeOfType<AuditListRejected>().Field.ShouldBe(field);

    [Fact]
    public async Task OverlongFiltersAreRejected()
    {
        var overlong = new string('a', ListAuditEventsHandler.LongestFilter + 1);

        (await ListAsync(actor: overlong)).ShouldBeOfType<AuditListRejected>().Field.ShouldBe("actor");
        (await ListAsync(action: overlong)).ShouldBeOfType<AuditListRejected>().Field.ShouldBe("action");
        (await ListAsync(actor: overlong[1..], action: overlong[1..])).ShouldBeOfType<AuditEventsListed>();
    }

    private static AuditEntryView Row(string at, string actor = "user:abc") =>
        new(new AuditEventId(Guid.NewGuid()), DateTimeOffset.Parse(at, CultureInfo.InvariantCulture), actor, "team.created", "Team/abc", "{}", null);

    private Task<AuditListResult> ListAsync(
        int? limit = null,
        string from = "2026-11-01",
        string to = "2026-11-30",
        string? actor = null,
        string? action = null,
        string? after = null) =>
        new ListAuditEventsHandler(_reads, _settings, _accounts).HandleAsync(
            new ListAuditEventsQuery(Company, DateOnly.Parse(from, CultureInfo.InvariantCulture), DateOnly.Parse(to, CultureInfo.InvariantCulture), actor, action, after, limit),
            CancellationToken.None);
}
