using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aspire.Hosting.ApplicationModel;
using Attendance.Domain.Shifts;
using Microsoft.Extensions.DependencyInjection;

namespace Attendance.EndToEnd.Tests;

[Collection(SerialClocking.Name)]
public sealed class ClockingTests
{
    private const string Redis = "redis";
    private readonly AppHostFixture _fixture;

    public ClockingTests(AppHostFixture fixture)
    {
        _fixture = fixture;
        fixture.TimeSources.Reset();
    }

    [Fact]
    public async Task ClockingUsesTheProvidersTimeAndIgnoresTheClients()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var employee = await Clocking.NewEmployeeAsync(_fixture, "clara", cancellationToken);
        var clientTime = new { occurredAt = "2020-01-01T00:00:00Z", source = "client" };

        using var clockIn = await employee.Browser.ClockAsync(Clocking.In, Guid.NewGuid(), cancellationToken, clientTime);

        clockIn.StatusCode.ShouldBe(HttpStatusCode.Created, await clockIn.Content.ReadAsStringAsync(cancellationToken));
        var opened = await clockIn.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        opened.GetProperty("status").GetString().ShouldBe("Open");
        var start = opened.GetProperty("clockIn");
        start.GetProperty("source").GetString().ShouldBe(FakeTimeSources.TimeNow);
        start.GetProperty("verified").GetBoolean().ShouldBeTrue();
        start.GetProperty("timeZone").GetString().ShouldBe(Companies.Zurich);
        (start.GetProperty("utc").GetDateTimeOffset() - DateTimeOffset.UtcNow).Duration().ShouldBeLessThan(TimeSpan.FromMinutes(1));
        var status = await employee.Browser.ReadAsync(Clocking.Status, cancellationToken);
        status.GetProperty("state").GetString().ShouldBe("In");
        status.GetProperty("openShift").GetProperty("shiftId").GetGuid().ShouldBe(opened.GetProperty("shiftId").GetGuid());

        using var clockOut = await employee.Browser.ClockAsync(Clocking.Out, Guid.NewGuid(), cancellationToken, clientTime);

        clockOut.StatusCode.ShouldBe(HttpStatusCode.OK, await clockOut.Content.ReadAsStringAsync(cancellationToken));
        var closed = await clockOut.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        closed.GetProperty("status").GetString().ShouldBe("Closed");
        closed.GetProperty("clockOut").GetProperty("source").GetString().ShouldBe(FakeTimeSources.TimeNow);
        closed.GetProperty("durationSeconds").GetInt64().ShouldBeGreaterThanOrEqualTo(0);
        (await employee.Browser.ReadAsync(Clocking.Status, cancellationToken)).GetProperty("state").GetString().ShouldBe("Out");
        var punches = await _fixture.ClockEventsAsync(employee.SignInName, cancellationToken);
        punches.Select(row => (byte)row[0]).ShouldBe([(byte)ClockEventKind.In, (byte)ClockEventKind.Out]);
        foreach (var punch in punches)
        {
            punch[1].ShouldBe(FakeTimeSources.TimeNow);
            Math.Abs((long)punch[2]).ShouldBeLessThan(TimeSpan.TicksPerMinute);
            ((string)punch[3]).ShouldContain("utc_datetime");
        }
    }

    [Fact]
    public async Task TheDocumentAsksForAKeyAndNoBody()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var browser = _fixture.NewBrowser();

        var document = JsonNode.Parse((await browser.ReadAsync("/openapi/v1.json", cancellationToken)).GetRawText())!;

        foreach (var action in new[] { Clocking.In, Clocking.Out })
        {
            var operation = document["paths"]![$"/api/v1/me/{action}"]!["post"]!;
            operation["requestBody"].ShouldBeNull();
            var key = operation["parameters"]!.AsArray().Single(parameter => string.Equals((string?)parameter!["name"], "Idempotency-Key", StringComparison.Ordinal))!;
            ((string?)key["in"]).ShouldBe("header");
            ((bool?)key["required"]).ShouldBe(true);
        }
    }

    [Fact]
    public async Task ARetryWithTheSameKeyReplaysTheSameBytes()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var employee = await Clocking.NewEmployeeAsync(_fixture, "ben", cancellationToken);
        var key = Guid.NewGuid();

        using var first = await employee.Browser.ClockAsync(Clocking.In, key, cancellationToken);
        using var second = await employee.Browser.ClockAsync(Clocking.In, key, cancellationToken);

        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        second.StatusCode.ShouldBe(HttpStatusCode.Created);
        second.Content.Headers.ContentType!.MediaType.ShouldBe("application/json");
        (await second.Content.ReadAsByteArrayAsync(cancellationToken)).ShouldBe(await first.Content.ReadAsByteArrayAsync(cancellationToken));
        (await _fixture.ShiftsAsync(employee.SignInName, cancellationToken)).Count.ShouldBe(1);
        (await _fixture.ClockEventsAsync(employee.SignInName, cancellationToken)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task ParallelRetriesOfOneKeyMakeOneShift()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var employee = await Clocking.NewEmployeeAsync(_fixture, "pia", cancellationToken);
        var key = Guid.NewGuid();

        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => employee.Browser.ClockAsync(Clocking.In, key, cancellationToken)));

        try
        {
            responses.Select(response => response.StatusCode).ShouldContain(HttpStatusCode.Created);
            var created = new List<string>();
            foreach (var response in responses)
            {
                if (response.StatusCode == HttpStatusCode.Created)
                {
                    created.Add(await response.Content.ReadAsStringAsync(cancellationToken));
                    continue;
                }

                response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
                (await BrowserClient.ProblemCodeAsync(response, cancellationToken)).ShouldBe("request-in-progress");
                response.Headers.RetryAfter!.Delta.ShouldBe(TimeSpan.FromSeconds(1));
            }

            created.Distinct(StringComparer.Ordinal).Count().ShouldBe(1);
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }

        (await _fixture.ShiftsAsync(employee.SignInName, cancellationToken)).Count.ShouldBe(1);
        (await _fixture.ClockEventsAsync(employee.SignInName, cancellationToken)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task TwoDevicesClockingInTogetherOpenOneShift()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var employee = await Clocking.NewEmployeeAsync(_fixture, "duo", cancellationToken);
        using var tablet = _fixture.NewBrowser();
        (await tablet.SignInAsync(employee.SignInName, People.Password, cancellationToken)).ShouldBe(BrowserClient.SignedIn);
        _fixture.TimeSources.Script(FakeTimeSources.TimeNow, delay: TimeSpan.FromMilliseconds(300));

        var responses = await Task.WhenAll(
            employee.Browser.ClockAsync(Clocking.In, Guid.NewGuid(), cancellationToken),
            tablet.ClockAsync(Clocking.In, Guid.NewGuid(), cancellationToken));

        try
        {
            responses.Select(response => response.StatusCode).Order().ShouldBe([HttpStatusCode.Created, HttpStatusCode.Conflict]);
            var loser = responses.Single(response => response.StatusCode == HttpStatusCode.Conflict);
            (await BrowserClient.ProblemCodeAsync(loser, cancellationToken)).ShouldBe("already-clocked-in");
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }

        (await _fixture.ShiftsAsync(employee.SignInName, cancellationToken)).ShouldHaveSingleItem()[0].ShouldBe((byte)ShiftStatus.Open);
    }

    [Fact]
    public async Task KeysAreRequiredAndBelongToOneAction()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var employee = await Clocking.NewEmployeeAsync(_fixture, "kim", cancellationToken);
        var key = Guid.NewGuid();

        using var missing = await employee.Browser.ClockAsync(Clocking.In, null, cancellationToken);
        using var clockIn = await employee.Browser.ClockAsync(Clocking.In, key, cancellationToken);
        using var reused = await employee.Browser.ClockAsync(Clocking.Out, key, cancellationToken);

        missing.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await BrowserClient.ProblemCodeAsync(missing, cancellationToken)).ShouldBe("idempotency-key-required");
        clockIn.StatusCode.ShouldBe(HttpStatusCode.Created);
        reused.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await BrowserClient.ProblemCodeAsync(reused, cancellationToken)).ShouldBe("idempotency-key-reused");
        (await _fixture.ShiftsAsync(employee.SignInName, cancellationToken)).ShouldHaveSingleItem()[0].ShouldBe((byte)ShiftStatus.Open);
    }

    [Fact]
    public async Task ClockActionsBeyondThePerUserLimitAreRefused()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var employee = await Clocking.NewEmployeeAsync(_fixture, "rapid", cancellationToken);

        for (var attempt = 0; attempt < AppHostFixture.ClockActionsPerUserPerMinute; attempt++)
        {
            using var allowed = await employee.Browser.ClockAsync(Clocking.In, Guid.NewGuid(), cancellationToken);
            allowed.StatusCode.ShouldNotBe(HttpStatusCode.TooManyRequests);
        }

        using var refused = await employee.Browser.ClockAsync(Clocking.In, Guid.NewGuid(), cancellationToken);

        refused.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        (await BrowserClient.ProblemCodeAsync(refused, cancellationToken)).ShouldBe("rate-limited");
        refused.Headers.RetryAfter!.Delta!.Value.ShouldBeGreaterThan(TimeSpan.Zero);
        (await employee.Browser.ReadAsync(Clocking.Status, cancellationToken)).GetProperty("state").GetString().ShouldBe("In");
    }

    [Fact]
    public async Task ClockActionsBeyondThePerCompanyLimitAreRefused()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(_fixture, cancellationToken);
        var first = await People.ClockingEmployeeAsync(_fixture, company, "una", cancellationToken);
        var second = await People.ClockingEmployeeAsync(_fixture, company, "dos", cancellationToken);

        foreach (var employee in new[] { first, second })
        {
            for (var attempt = 0; attempt < AppHostFixture.ClockActionsPerCompanyPerMinute / 2; attempt++)
            {
                using var allowed = await employee.Browser.ClockAsync(Clocking.In, Guid.NewGuid(), cancellationToken);
                allowed.StatusCode.ShouldNotBe(HttpStatusCode.TooManyRequests);
            }
        }

        using var refused = await second.Browser.ClockAsync(Clocking.In, Guid.NewGuid(), cancellationToken);

        refused.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        (await BrowserClient.ProblemCodeAsync(refused, cancellationToken)).ShouldBe("rate-limited");
    }

    [Fact]
    public async Task AnAdminWithoutAnEmployeeRecordCannotClock()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(_fixture, cancellationToken);

        using var clockIn = await company.Admin.ClockAsync(Clocking.In, Guid.NewGuid(), cancellationToken);
        using var status = await company.Admin.GetAsync(Clocking.Status, cancellationToken);
        using var timesheet = await company.Admin.GetAsync("/api/v1/me/timesheet?from=2026-12-01&to=2026-12-01", cancellationToken);

        foreach (var response in new[] { clockIn, status, timesheet })
        {
            response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await BrowserClient.ProblemCodeAsync(response, cancellationToken)).ShouldBe("not-an-employee");
        }
    }

    [Fact]
    public async Task ClockingWorksWhileRedisIsStopped()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var employee = await Clocking.NewEmployeeAsync(_fixture, "rhea", cancellationToken);
        var commands = _fixture.Application.Services.GetRequiredService<ResourceCommandService>();
        var notifications = _fixture.Application.Services.GetRequiredService<ResourceNotificationService>();

        var stopped = await commands.ExecuteCommandAsync(Redis, KnownResourceCommands.StopCommand, cancellationToken);
        stopped.Success.ShouldBeTrue(stopped.Message);
        try
        {
            await notifications.WaitForResourceAsync(Redis, KnownResourceStates.TerminalStates, cancellationToken);
            await Clocking.ClockNowAsync(employee, Clocking.In, HttpStatusCode.Created, cancellationToken);
            await Clocking.ClockNowAsync(employee, Clocking.Out, HttpStatusCode.OK, cancellationToken);
        }
        finally
        {
            using var restart = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            var started = await commands.ExecuteCommandAsync(Redis, KnownResourceCommands.StartCommand, restart.Token);
            started.Success.ShouldBeTrue(started.Message);
            await notifications.WaitForResourceHealthyAsync(Redis, restart.Token);
        }
    }
}
