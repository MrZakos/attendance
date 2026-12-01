using System.Security.Claims;
using System.Security.Cryptography;
using Attendance.Infrastructure.Accounts;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Attendance.Api.Auth;

public sealed class SqlTicketStore(
    IDbContextFactory<AccountsDbContext> contexts,
    IDataProtectionProvider protection,
    IOptions<AuthSettings> settings,
    TimeProvider clock) : ITicketStore
{
    private const string Purpose = "Attendance.AuthSessions";
    private readonly IDataProtector _protector = protection.CreateProtector(Purpose);

    public Task<string> StoreAsync(AuthenticationTicket ticket) => StoreAsync(ticket, CancellationToken.None);

    public async Task<string> StoreAsync(AuthenticationTicket ticket, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ticket);

        var key = Guid.NewGuid();
        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        db.AuthSessions.Add(new AuthSession
        {
            Key = key,
            UserId = UserOf(ticket),
            SignedInAtUtc = (SessionFacts.SignedInAt(ticket.Principal) ?? clock.GetUtcNow()).UtcDateTime,
            ExpiresAtUtc = ExpiresAt(ticket),
            Ticket = _protector.Protect(TicketSerializer.Default.Serialize(ticket)),
        });
        await db.SaveChangesAsync(cancellationToken);
        return key.ToString("N");
    }

    public Task RenewAsync(string key, AuthenticationTicket ticket) => RenewAsync(key, ticket, CancellationToken.None);

    public async Task RenewAsync(string key, AuthenticationTicket ticket, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ticket);

        if (!Guid.TryParseExact(key, "N", out var sessionKey))
        {
            return;
        }

        var userId = UserOf(ticket);
        var signedInAt = SessionFacts.SignedInAt(ticket.Principal)?.UtcDateTime;
        var protectedTicket = _protector.Protect(TicketSerializer.Default.Serialize(ticket));
        var expires = ExpiresAt(ticket);
        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        var renewed = await db.AuthSessions
            .Where(session => session.Key == sessionKey && session.UserId == userId && session.SignedInAtUtc == signedInAt)
            .ExecuteUpdateAsync(
                set => set.SetProperty(session => session.Ticket, protectedTicket).SetProperty(session => session.ExpiresAtUtc, expires),
                cancellationToken);
        if (renewed == 0)
        {
            await db.AuthSessions.Where(session => session.Key == sessionKey).ExecuteDeleteAsync(cancellationToken);
        }
    }

    public Task<AuthenticationTicket?> RetrieveAsync(string key) => RetrieveAsync(key, CancellationToken.None);

    public async Task<AuthenticationTicket?> RetrieveAsync(string key, CancellationToken cancellationToken)
    {
        if (!Guid.TryParseExact(key, "N", out var sessionKey))
        {
            return null;
        }

        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        var session = await db.AuthSessions.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Key == sessionKey, cancellationToken);
        if (session is null)
        {
            return null;
        }

        var now = clock.GetUtcNow().UtcDateTime;
        if (session.ExpiresAtUtc <= now || session.SignedInAtUtc + AuthSettings.MaximumSessionLifetime <= now)
        {
            await db.AuthSessions.Where(candidate => candidate.Key == sessionKey).ExecuteDeleteAsync(cancellationToken);
            return null;
        }

        try
        {
            return TicketSerializer.Default.Deserialize(_protector.Unprotect(session.Ticket));
        }
        catch (CryptographicException)
        {
            await db.AuthSessions.Where(candidate => candidate.Key == sessionKey).ExecuteDeleteAsync(cancellationToken);
            return null;
        }
    }

    public Task RemoveAsync(string key) => RemoveAsync(key, CancellationToken.None);

    public async Task RemoveAsync(string key, CancellationToken cancellationToken)
    {
        if (!Guid.TryParseExact(key, "N", out var sessionKey))
        {
            return;
        }

        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        await db.AuthSessions.Where(session => session.Key == sessionKey).ExecuteDeleteAsync(cancellationToken);
    }

    public async Task EndAllAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        await db.AuthSessions.Where(session => session.UserId == userId).ExecuteDeleteAsync(cancellationToken);
    }

    private static Guid UserOf(AuthenticationTicket ticket) =>
        Guid.Parse(ticket.Principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new InvalidOperationException("The session has no user."));

    private DateTime ExpiresAt(AuthenticationTicket ticket) =>
        (ticket.Properties.ExpiresUtc ?? clock.GetUtcNow() + settings.Value.SessionIdleTimeout).UtcDateTime;
}
