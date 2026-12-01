using System.Text;
using Attendance.Infrastructure.Accounts;

namespace Attendance.Infrastructure.Tests;

public sealed class TotpTests
{
    private static readonly string RfcKey = Base32.Encode(Encoding.ASCII.GetBytes("12345678901234567890"));

    [Theory]
    [InlineData(59, "287082")]
    [InlineData(1111111109, "081804")]
    [InlineData(1111111111, "050471")]
    [InlineData(1234567890, "005924")]
    [InlineData(2000000000, "279037")]
    public void CodesMatchTheRfc6238Vectors(long unixSeconds, string code) =>
        Totp.Code(RfcKey, Totp.StepAt(DateTimeOffset.FromUnixTimeSeconds(unixSeconds))).ShouldBe(code);

    [Theory]
    [InlineData(-1, true)]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(2, false)]
    [InlineData(-2, false)]
    public void OnlyTheNeighbouringStepsAreAccepted(int stepOffset, bool accepted)
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1111111111);
        var code = Totp.Code(RfcKey, Totp.StepAt(now) + stepOffset);

        Totp.TryMatch(RfcKey, code, now, out _).ShouldBe(accepted);
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData("12a456")]
    [InlineData(null)]
    public void MalformedCodesAreRefused(string? code) => Totp.TryMatch(RfcKey, code, DateTimeOffset.UnixEpoch, out _).ShouldBeFalse();

    [Fact]
    public void Base32RoundTripsAndIgnoresCaseAndSpaces()
    {
        var key = Totp.NewKey();

        Base32.Decode(Base32.Grouped(key)).ShouldBe(Base32.Decode(key));
        Base32.Encode(Base32.Decode(key)).ShouldBe(key);
    }

    [Fact]
    public void AuthenticatorUriNamesTheIssuerAndAccount() =>
        Totp.AuthenticatorUri("Attendance", "anna.meier@muster", "ABCDEF").ShouldBe("otpauth://totp/Attendance:anna.meier%40muster?secret=ABCDEF&issuer=Attendance&digits=6");
}
