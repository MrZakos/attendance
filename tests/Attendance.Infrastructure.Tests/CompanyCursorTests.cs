using Attendance.Domain.Identity;
using Attendance.Infrastructure.Jobs;
using Microsoft.Extensions.Logging.Abstractions;

namespace Attendance.Infrastructure.Tests;

public sealed class CompanyCursorTests
{
    private static readonly TenantId[] Companies = [.. Enumerable.Range(1, 4).Select(number => new TenantId(new Guid(number, 0, 0, new byte[8])))];
    private readonly CompanyCursor _cursor = new(NullLogger.Instance);

    [Fact]
    public async Task EveryCompanyRunsWhenOneFailsAndTheRunThenFails()
    {
        var visited = new List<TenantId>();

        var failure = await Should.ThrowAsync<InvalidOperationException>(() => _cursor.ForEachAsync(
            Companies,
            (company, _) =>
            {
                visited.Add(company);
                return company == Companies[1] ? Task.FromException(new InvalidOperationException("Broken company.")) : Task.CompletedTask;
            },
            CancellationToken.None));

        visited.ShouldBe(Companies);
        failure.Message.ShouldContain("1 of 4");
    }

    [Fact]
    public async Task ARunCutShortResumesAtTheCompanyItStoppedOn()
    {
        using var budget = new CancellationTokenSource();
        var visited = new List<TenantId>();

        await Should.ThrowAsync<OperationCanceledException>(() => _cursor.ForEachAsync(
            Companies,
            async (company, token) =>
            {
                visited.Add(company);
                if (company == Companies[2])
                {
                    await budget.CancelAsync();
                    token.ThrowIfCancellationRequested();
                }
            },
            budget.Token));
        visited.ShouldBe(Companies[..3]);

        visited.Clear();
        await _cursor.ForEachAsync(Companies, (company, _) => Record(visited, company), CancellationToken.None);

        visited.ShouldBe([Companies[2], Companies[3], Companies[0], Companies[1]]);
    }

    [Fact]
    public async Task ARunAfterAFullOneStartsPastItsLastCompanyEvenWhenTheListShrinks()
    {
        var visited = new List<TenantId>();

        await _cursor.ForEachAsync(Companies, (company, _) => Record(visited, company), CancellationToken.None);
        await _cursor.ForEachAsync(Companies[..3], (company, _) => Record(visited, company), CancellationToken.None);

        visited.ShouldBe([.. Companies, Companies[1], Companies[2], Companies[0]]);
    }

    private static Task Record(List<TenantId> visited, TenantId company)
    {
        visited.Add(company);
        return Task.CompletedTask;
    }
}
