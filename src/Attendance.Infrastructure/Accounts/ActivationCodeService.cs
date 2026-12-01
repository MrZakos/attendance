using System.Security.Cryptography;
using System.Text;
using Attendance.Application.Accounts;
using Attendance.Domain.Accounts;
using Attendance.Domain.Identity;
using Attendance.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Attendance.Infrastructure.Accounts;

public sealed class ActivationCodeService(AccountsDbContext db, UserManager<AttendanceUser> users, TimeProvider clock)
{
    public const int GeneratedLength = 12;
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(72);
    private const int ShortestAccepted = 12;
    private const int LongestAccepted = 32;
    private const int GroupLength = 4;
    private const string CrockfordAlphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    public async Task<IssuedActivationCode> IssueAsync(AttendanceUser user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);

        IssuedActivationCode? issued = null;
        await db.InTransactionAsync(async token => issued = await IssueNewWithinTransactionAsync(user.Id, token), cancellationToken);
        return issued!;
    }

    public async Task<bool> EnsureCodeAsync(AttendanceUser user, string code, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);

        var normalized = Normalize(code) ?? throw new ArgumentException("The activation code has an invalid format.", nameof(code));
        var latest = await db.ActivationCodes.AsNoTracking()
            .Where(candidate => candidate.UserId == user.Id)
            .OrderByDescending(candidate => candidate.CreatedAtUtc)
            .Select(candidate => candidate.CodeHash)
            .FirstOrDefaultAsync(cancellationToken);
        if (string.Equals(latest, Hash(normalized), StringComparison.Ordinal))
        {
            return false;
        }

        await db.InTransactionAsync(async token => await IssueWithinTransactionAsync(user.Id, normalized, token), cancellationToken);
        return true;
    }

    public async Task<ActivationResult> RedeemAsync(string? signInName, string? code, string? password, CancellationToken cancellationToken)
    {
        var normalized = Normalize(code);
        if (normalized is null || string.IsNullOrEmpty(password) || !SignInName.TryParse(signInName, out var name))
        {
            return new ActivationRefused();
        }

        var user = await users.FindByNameAsync(name.ToString());
        if (user is null)
        {
            return new ActivationRefused();
        }

        if (!user.IsActive || await users.IsLockedOutAsync(user))
        {
            return new ActivationRefused(user);
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var hash = Encoding.ASCII.GetBytes(Hash(normalized));
        var live = await db.ActivationCodes.AsNoTracking()
            .Where(candidate => candidate.UserId == user.Id && candidate.UsedAtUtc == null && candidate.RevokedAtUtc == null && candidate.ExpiresAtUtc > now)
            .ToListAsync(cancellationToken);
        var match = live.Find(candidate => CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(candidate.CodeHash), hash));
        if (match is null)
        {
            await users.AccessFailedAsync(user);
            return new ActivationRefused(user);
        }

        var problems = await PasswordProblemsAsync(user, password);
        if (problems.Count > 0)
        {
            return new ActivationPasswordRejected(problems);
        }

        return await ConsumeAsync(user, match.Id, password, now, cancellationToken)
            ? new AccountActivated(user.Id, user.TenantId)
            : new ActivationRefused(user);
    }

    public static string? Normalize(string? code)
    {
        if (code is null)
        {
            return null;
        }

        var compact = string.Concat(code.Where(character => !char.IsWhiteSpace(character) && character != '-')).ToUpperInvariant();
        return compact.Length is >= ShortestAccepted and <= LongestAccepted && compact.All(char.IsAsciiLetterOrDigit) ? compact : null;
    }

    private Task<bool> ConsumeAsync(AttendanceUser user, Guid codeId, string password, DateTime now, CancellationToken cancellationToken) =>
        db.InTransactionAsync(async token =>
        {
            if (user.TenantId is { } company)
            {
                await AccountLocks.TakeCompanyLockAsync(db, new TenantId(company), token);
            }

            var consumed = await db.ActivationCodes
                .Where(candidate => candidate.Id == codeId && candidate.UsedAtUtc == null && candidate.RevokedAtUtc == null)
                .ExecuteUpdateAsync(set => set.SetProperty(candidate => candidate.UsedAtUtc, now), token) == 1;
            if (!consumed)
            {
                return false;
            }

            var account = await users.FindByIdAsync(user.Id.ToString())
                ?? throw new InvalidOperationException("The account disappeared during activation.");
            if (await users.HasPasswordAsync(account))
            {
                Ensure(await users.RemovePasswordAsync(account));
            }

            Ensure(await users.AddPasswordAsync(account, password));
            Ensure(await users.ResetAccessFailedCountAsync(account));
            await db.AuthSessions.Where(session => session.UserId == account.Id).ExecuteDeleteAsync(token);
            return true;
        }, cancellationToken);

    internal Task<IssuedActivationCode> IssueNewWithinTransactionAsync(Guid userId, CancellationToken cancellationToken) =>
        IssueWithinTransactionAsync(userId, NewCode(), cancellationToken);

    internal async Task<IssuedActivationCode> IssueWithinTransactionAsync(Guid userId, string code, CancellationToken cancellationToken)
    {
        var normalized = Normalize(code) ?? throw new ArgumentException("The activation code has an invalid format.", nameof(code));
        var now = clock.GetUtcNow();
        var expires = now + Lifetime;
        await RevokeWithinTransactionAsync(userId, cancellationToken);
        db.ActivationCodes.Add(new ActivationCode
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            CodeHash = Hash(normalized),
            CreatedAtUtc = now.UtcDateTime,
            ExpiresAtUtc = expires.UtcDateTime,
        });
        await db.SaveChangesAsync(cancellationToken);
        return new IssuedActivationCode(Display(normalized), expires);
    }

    internal Task RevokeWithinTransactionAsync(Guid userId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        return db.ActivationCodes
            .Where(live => live.UserId == userId && live.UsedAtUtc == null && live.RevokedAtUtc == null)
            .ExecuteUpdateAsync(set => set.SetProperty(live => live.RevokedAtUtc, now), cancellationToken);
    }

    internal static string Hash(string normalized) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)));

    private static string NewCode() => RandomNumberGenerator.GetString(CrockfordAlphabet, GeneratedLength);

    private static string Display(string normalized) =>
        normalized.Length == GeneratedLength ? string.Join('-', normalized.Chunk(GroupLength).Select(group => new string(group))) : normalized;

    private async Task<IReadOnlyList<string>> PasswordProblemsAsync(AttendanceUser user, string password)
    {
        var problems = new List<string>();
        foreach (var validator in users.PasswordValidators)
        {
            var result = await validator.ValidateAsync(users, user, password);
            problems.AddRange(result.Errors.Select(error => error.Code));
        }

        return problems;
    }

    private static void Ensure(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException($"Activation failed: {string.Join(", ", result.Errors.Select(error => error.Code))}");
        }
    }
}
