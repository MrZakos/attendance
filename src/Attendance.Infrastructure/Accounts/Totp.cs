using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Attendance.Infrastructure.Accounts;

public static class Totp
{
    public const int Digits = 6;
    private const int StepSeconds = 30;
    private const int AcceptedStepsAround = 1;
    private const int KeyBytes = 20;
    private const int Modulus = 1_000_000;

    public static string NewKey() => Base32.Encode(RandomNumberGenerator.GetBytes(KeyBytes));

    public static long StepAt(DateTimeOffset time) => time.ToUnixTimeSeconds() / StepSeconds;

    [SuppressMessage("Security", "CA5350:Do Not Use Weak Cryptographic Algorithms", Justification = "RFC 6238 authenticator apps compute HMAC-SHA1.")]
    public static string Code(string key, long step)
    {
        Span<byte> counter = stackalloc byte[sizeof(long)];
        BinaryPrimitives.WriteInt64BigEndian(counter, step);
        Span<byte> hash = stackalloc byte[HMACSHA1.HashSizeInBytes];
        HMACSHA1.HashData(Base32.Decode(key), counter, hash);
        var offset = hash[^1] & 0x0F;
        var value = BinaryPrimitives.ReadInt32BigEndian(hash.Slice(offset, sizeof(int))) & int.MaxValue;
        return (value % Modulus).ToString("D6", CultureInfo.InvariantCulture);
    }

    public static bool TryMatch(string key, string? code, DateTimeOffset now, out long matchedStep)
    {
        matchedStep = 0;
        var typed = code?.Replace(" ", string.Empty, StringComparison.Ordinal).Trim();
        if (typed is not { Length: Digits } || !typed.All(char.IsAsciiDigit))
        {
            return false;
        }

        var current = StepAt(now);
        var typedBytes = Encoding.ASCII.GetBytes(typed);
        for (var step = current - AcceptedStepsAround; step <= current + AcceptedStepsAround; step++)
        {
            if (CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Code(key, step)), typedBytes))
            {
                matchedStep = step;
                return true;
            }
        }

        return false;
    }

    public static string AuthenticatorUri(string issuer, string account, string key) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"otpauth://totp/{Uri.EscapeDataString(issuer)}:{Uri.EscapeDataString(account)}?secret={key}&issuer={Uri.EscapeDataString(issuer)}&digits={Digits}");
}
