using System.Globalization;
using Attendance.Application.Audit.ListAuditEvents;
using Attendance.Application.Paging;
using Attendance.Domain.Identity;

namespace Attendance.Application.Tests;

public sealed class AuditQueryTests
{
    private static readonly TenantId Company = new(Guid.NewGuid());
    private readonly FakeAuditReads _reads = new();
    private readonly FakeClockSettings _settings = new();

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
    public async Task TheLastPageHasNoCursor()
    {
        _reads.Rows.Add(Row("2026-11-03T10:00:00Z"));

        (await ListAsync(limit: 2)).ShouldBeOfType<AuditEventsListed>().Page.Next.ShouldBeNull();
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
    public async Task TheLongestRangeAndTheLargestPageAreAccepted(int limit, string from, string to) =>
        (await ListAsync(limit: limit, from: from, to: to)).ShouldBeOfType<AuditEventsListed>();

    [Theory]
    [InlineData(0, "2026-11-01", "2026-11-30", null, null, null, "limit")]
    [InlineData(101, "2026-11-01", "2026-11-30", null, null, null, "limit")]
    [InlineData(10, "2026-11-30", "2026-11-01", null, null, null, "to")]
    [InlineData(10, "2026-11-01", "2026-12-02", null, null, null, "to")]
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

    private static AuditEntryView Row(string at) =>
        new(new AuditEventId(Guid.NewGuid()), DateTimeOffset.Parse(at, CultureInfo.InvariantCulture), "user:abc", "team.created", "Team/abc", "{}", null);

    private Task<AuditListResult> ListAsync(
        int? limit = null,
        string from = "2026-11-01",
        string to = "2026-11-30",
        string? actor = null,
        string? action = null,
        string? after = null) =>
        new ListAuditEventsHandler(_reads, _settings).HandleAsync(
            new ListAuditEventsQuery(Company, DateOnly.Parse(from, CultureInfo.InvariantCulture), DateOnly.Parse(to, CultureInfo.InvariantCulture), actor, action, after, limit),
            CancellationToken.None);
}
