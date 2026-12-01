using Attendance.Infrastructure.Accounts;

namespace Attendance.Infrastructure.Tests;

public sealed class AccountRulesTests
{
    [Theory]
    [InlineData("abcd-efgh-jkmn", "ABCDEFGHJKMN")]
    [InlineData(" ABCD EFGH JKMN ", "ABCDEFGHJKMN")]
    [InlineData("A1B2C3D4E5F6G7H8J9K0", "A1B2C3D4E5F6G7H8J9K0")]
    public void ActivationCodesAreNormalised(string typed, string normalised) =>
        ActivationCodeService.Normalize(typed).ShouldBe(normalised);

    [Theory]
    [InlineData("ABCD-EFGH")]
    [InlineData("ABCD-EFGH-JKM!")]
    [InlineData("ABCDEFGHJKMNPQRSTVWXYZ0123456789ABC")]
    [InlineData(null)]
    public void MalformedActivationCodesAreRefused(string? typed) => ActivationCodeService.Normalize(typed).ShouldBeNull();

    [Fact]
    public void RecoveryCodesIgnoreCaseSpacesAndDashes() =>
        RecoveryCodes.Normalize("ab12c-de34f").ShouldBe(RecoveryCodes.Normalize(" AB12CDE34F "));

    [Theory]
    [InlineData("1qaz2wsx3edc", "PasswordTooCommon")]
    [InlineData("hello-anna.meier-again", "PasswordContainsName")]
    public async Task WeakPasswordsAreNamed(string password, string error)
    {
        var result = await new CommonPasswordValidator().ValidateAsync(null!, User(), password);

        result.Succeeded.ShouldBeFalse();
        result.Errors.ShouldContain(failure => string.Equals(failure.Code, error, StringComparison.Ordinal));
    }

    [Fact]
    public async Task OverlongPasswordIsRefused()
    {
        var result = await new CommonPasswordValidator().ValidateAsync(null!, User(), new string('x', CommonPasswordValidator.MaxLength + 1));

        result.Errors.ShouldContain(failure => string.Equals(failure.Code, "PasswordTooLong", StringComparison.Ordinal));
    }

    [Fact]
    public async Task UncommonPasswordPasses() =>
        (await new CommonPasswordValidator().ValidateAsync(null!, User(), "Violet-Lantern-Harbour-48")).Succeeded.ShouldBeTrue();

    private static AttendanceUser User() => new() { UserName = "anna.meier@muster" };
}
