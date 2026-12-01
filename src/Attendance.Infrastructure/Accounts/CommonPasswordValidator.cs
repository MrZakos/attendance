using System.Collections.Frozen;
using Attendance.Domain.Accounts;
using Microsoft.AspNetCore.Identity;

namespace Attendance.Infrastructure.Accounts;

public sealed class CommonPasswordValidator : IPasswordValidator<AttendanceUser>
{
    public const int MaxLength = 128;
    private const string ListResource = "Attendance.Infrastructure.Accounts.common-passwords.txt";
    private static readonly Lazy<FrozenSet<string>> Common = new(Load);

    public Task<IdentityResult> ValidateAsync(UserManager<AttendanceUser> manager, AttendanceUser user, string? password)
    {
        ArgumentNullException.ThrowIfNull(user);

        if (password is null)
        {
            return Task.FromResult(IdentityResult.Failed(new IdentityError { Code = "PasswordRequired", Description = "A password is required." }));
        }

        var errors = new List<IdentityError>();
        if (password.Length > MaxLength)
        {
            errors.Add(new IdentityError { Code = "PasswordTooLong", Description = $"Passwords have at most {MaxLength} characters." });
        }

        if (Common.Value.Contains(password.ToLowerInvariant()))
        {
            errors.Add(new IdentityError { Code = "PasswordTooCommon", Description = "This password is among the most common ones." });
        }

        if (SignInName.TryParse(user.UserName, out var name) && password.Contains(name.LocalName, StringComparison.OrdinalIgnoreCase))
        {
            errors.Add(new IdentityError { Code = "PasswordContainsName", Description = "The password must not contain the sign-in name." });
        }

        return Task.FromResult(errors.Count == 0 ? IdentityResult.Success : IdentityResult.Failed([.. errors]));
    }

    private static FrozenSet<string> Load()
    {
        using var stream = typeof(CommonPasswordValidator).Assembly.GetManifestResourceStream(ListResource)
            ?? throw new InvalidOperationException($"The resource {ListResource} is missing.");
        using var reader = new StreamReader(stream);
        var passwords = new HashSet<string>(StringComparer.Ordinal);
        while (reader.ReadLine() is { } line)
        {
            if (line.Length > 0)
            {
                passwords.Add(line);
            }
        }

        return passwords.ToFrozenSet(StringComparer.Ordinal);
    }
}
