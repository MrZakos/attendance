using System.Security.Cryptography;
using System.Text;
using Attendance.Application.Idempotency;
using Attendance.Application.Persistence;
using Attendance.Domain.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using static Attendance.EndToEnd.Tests.Companies;

namespace Attendance.EndToEnd.Tests;

public sealed class IdempotencyStoreTests(AppHostFixture fixture)
{
    private const int ParallelClaims = 10;
    private static readonly IdempotencyResponse ClockedIn = new(201, """{"shiftId":"first"}""");
    private static readonly IdempotencyResponse ClockedInBySuccessor = new(201, """{"shiftId":"second"}""");

    [Fact]
    public async Task ClaimedKeyIsInProgressUntilCompletedAndThenReplays()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await CreateAsync(fixture, cancellationToken);
        var first = NewRequest("clock-in");

        await using var holder = fixture.RequestFor(company);
        (await Store(holder).ClaimAsync(first, cancellationToken)).ShouldBeOfType<IdempotencyClaimed>();
        (await ClaimAsync(company, Retry(first), cancellationToken)).ShouldBeOfType<IdempotencyInProgress>();

        Store(holder).StageCompletion(first, ClockedIn);
        (await UnitOfWork(holder).CommitAsync(cancellationToken)).ShouldBeOfType<Committed>();

        (await ClaimAsync(company, Retry(first), cancellationToken)).ShouldBeOfType<IdempotencyReplay>().Response.ShouldBe(ClockedIn);
    }

    [Fact]
    public async Task OnlyTheClaimThatCompletedSeesItsAnswer()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await CreateAsync(fixture, cancellationToken);
        var first = NewRequest("shift.correct");

        await using var holder = fixture.RequestFor(company);
        (await Store(holder).ClaimAsync(first, cancellationToken)).ShouldBeOfType<IdempotencyClaimed>();
        (await Store(holder).CompletedAnswerAsync(first, cancellationToken)).ShouldBeNull();

        Store(holder).StageCompletion(first, ClockedIn);
        (await UnitOfWork(holder).CommitAsync(cancellationToken)).ShouldBeOfType<Committed>();

        (await Store(holder).CompletedAnswerAsync(first, cancellationToken)).ShouldBe(ClockedIn);
        await using var another = fixture.RequestFor(company);
        (await Store(another).CompletedAnswerAsync(Retry(first), cancellationToken)).ShouldBeNull();
    }

    [Fact]
    public async Task DifferentRequestUnderTheSameKeyIsRefused()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await CreateAsync(fixture, cancellationToken);
        var first = NewRequest("clock-in");

        (await ClaimAsync(company, first, cancellationToken)).ShouldBeOfType<IdempotencyClaimed>();
        var different = first with { RequestHash = Hash("clock-out"), ClaimToken = Guid.NewGuid() };

        (await ClaimAsync(company, different, cancellationToken)).ShouldBeOfType<IdempotencyKeyReused>();
    }

    [Fact]
    public async Task ParallelClaimsGiveExactlyOneClaim()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await CreateAsync(fixture, cancellationToken);
        var first = NewRequest("clock-in");

        var outcomes = await Task.WhenAll(Enumerable.Range(0, ParallelClaims)
            .Select(_ => ClaimAsync(company, Retry(first), cancellationToken)));

        outcomes.OfType<IdempotencyClaimed>().Count().ShouldBe(1);
        outcomes.OfType<IdempotencyInProgress>().Count().ShouldBe(ParallelClaims - 1);
    }

    [Fact]
    public async Task RetriedClaimWithTheSameTokenRecognisesItself()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await CreateAsync(fixture, cancellationToken);
        var first = NewRequest("clock-in");

        (await ClaimAsync(company, first, cancellationToken)).ShouldBeOfType<IdempotencyClaimed>();

        (await ClaimAsync(company, first, cancellationToken)).ShouldBeOfType<IdempotencyClaimed>();
    }

    [Fact]
    public async Task StaleClaimIsTakenOverAndTheFormerHolderCannotComplete()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await CreateAsync(fixture, cancellationToken);
        var first = NewRequest("clock-in");
        var successor = Retry(first);

        await using var formerHolder = fixture.RequestFor(company);
        (await Store(formerHolder).ClaimAsync(first, cancellationToken)).ShouldBeOfType<IdempotencyClaimed>();
        await AgeAsync(first, "[ClaimedAtUtc] = DATEADD(minute, -1, [ClaimedAtUtc])", cancellationToken);

        await using var successorRequest = fixture.RequestFor(company);
        (await Store(successorRequest).ClaimAsync(successor, cancellationToken)).ShouldBeOfType<IdempotencyClaimed>();

        Store(formerHolder).StageCompletion(first, ClockedIn);
        (await UnitOfWork(formerHolder).CommitAsync(cancellationToken)).ShouldBeOfType<ConcurrencyConflict>();
        (await Store(successorRequest).CompleteWithoutChangesAsync(successor, ClockedInBySuccessor, cancellationToken)).ShouldBeTrue();

        (await ClaimAsync(company, Retry(first), cancellationToken)).ShouldBeOfType<IdempotencyReplay>().Response.ShouldBe(ClockedInBySuccessor);
    }

    [Fact]
    public async Task CompletedKeyIsNeverTakenOverEvenWhenItsClaimIsOld()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await CreateAsync(fixture, cancellationToken);
        var first = NewRequest("clock-in");

        await using (var holder = fixture.RequestFor(company))
        {
            (await Store(holder).ClaimAsync(first, cancellationToken)).ShouldBeOfType<IdempotencyClaimed>();
            (await Store(holder).CompleteWithoutChangesAsync(first, ClockedIn, cancellationToken)).ShouldBeTrue();
        }

        await AgeAsync(first, "[ClaimedAtUtc] = DATEADD(minute, -5, [ClaimedAtUtc])", cancellationToken);

        (await ClaimAsync(company, Retry(first), cancellationToken)).ShouldBeOfType<IdempotencyReplay>().Response.ShouldBe(ClockedIn);
    }

    [Fact]
    public async Task StaleClaimForADifferentRequestIsNotTakenOver()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await CreateAsync(fixture, cancellationToken);
        var first = NewRequest("clock-in");

        (await ClaimAsync(company, first, cancellationToken)).ShouldBeOfType<IdempotencyClaimed>();
        await AgeAsync(first, "[ClaimedAtUtc] = DATEADD(minute, -1, [ClaimedAtUtc])", cancellationToken);
        var different = first with { RequestHash = Hash("clock-out"), ClaimToken = Guid.NewGuid() };

        (await ClaimAsync(company, different, cancellationToken)).ShouldBeOfType<IdempotencyKeyReused>();
    }

    [Fact]
    public async Task RequestHashMustBeAFullSha256()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await CreateAsync(fixture, cancellationToken);
        var shortHash = NewRequest("clock-in") with { RequestHash = "ABC123" };

        await Should.ThrowAsync<ArgumentException>(() => ClaimAsync(company, shortHash, cancellationToken));
    }

    [Fact]
    public async Task ReleasedKeyCanBeClaimedAgain()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await CreateAsync(fixture, cancellationToken);
        var first = NewRequest("clock-in");

        await using var holder = fixture.RequestFor(company);
        (await Store(holder).ClaimAsync(first, cancellationToken)).ShouldBeOfType<IdempotencyClaimed>();
        await Store(holder).ReleaseAsync(first, cancellationToken);

        (await ClaimAsync(company, Retry(first), cancellationToken)).ShouldBeOfType<IdempotencyClaimed>();
    }

    [Fact]
    public async Task ExpiredKeyServesANewRequest()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await CreateAsync(fixture, cancellationToken);
        var first = NewRequest("clock-in");

        await using (var holder = fixture.RequestFor(company))
        {
            (await Store(holder).ClaimAsync(first, cancellationToken)).ShouldBeOfType<IdempotencyClaimed>();
            (await Store(holder).CompleteWithoutChangesAsync(first, ClockedIn, cancellationToken)).ShouldBeTrue();
        }

        await AgeAsync(first, "[ExpiresAtUtc] = DATEADD(hour, -1, SYSUTCDATETIME())", cancellationToken);
        var later = first with { RequestHash = Hash("clock-out"), ClaimToken = Guid.NewGuid() };

        (await ClaimAsync(company, later, cancellationToken)).ShouldBeOfType<IdempotencyClaimed>();
    }

    [Fact]
    public async Task SameKeyInAnotherCompanyIsIndependent()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var companyA = await CreateAsync(fixture, cancellationToken);
        var companyB = await CreateAsync(fixture, cancellationToken);
        var first = NewRequest("clock-in");

        (await ClaimAsync(companyA, first, cancellationToken)).ShouldBeOfType<IdempotencyClaimed>();

        (await ClaimAsync(companyB, Retry(first), cancellationToken)).ShouldBeOfType<IdempotencyClaimed>();
    }

    private static IdempotencyRequest NewRequest(string body) =>
        new(new UserId(Guid.NewGuid()), Guid.NewGuid(), Hash(body), Guid.NewGuid());

    private static IdempotencyRequest Retry(IdempotencyRequest request) => request with { ClaimToken = Guid.NewGuid() };

    private static string Hash(string body) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(body)));

    private static IIdempotencyStore Store(AsyncServiceScope request) => request.ServiceProvider.GetRequiredService<IIdempotencyStore>();

    private static IUnitOfWork UnitOfWork(AsyncServiceScope request) => request.ServiceProvider.GetRequiredService<IUnitOfWork>();

    private async Task<IdempotencyClaimResult> ClaimAsync(TenantId company, IdempotencyRequest request, CancellationToken cancellationToken)
    {
        await using var scope = fixture.RequestFor(company);
        return await Store(scope).ClaimAsync(request, cancellationToken);
    }

    private Task<int> AgeAsync(IdempotencyRequest request, string assignment, CancellationToken cancellationToken) =>
        fixture.ExecuteAsync(
            $"UPDATE [IdempotencyKeys] SET {assignment} WHERE [UserId] = @user AND [Key] = @key;",
            cancellationToken,
            new SqlParameter("@user", request.UserId.Value),
            new SqlParameter("@key", request.Key));
}
