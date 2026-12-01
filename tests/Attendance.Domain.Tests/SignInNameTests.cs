using Attendance.Domain.Accounts;

namespace Attendance.Domain.Tests;

public sealed class SignInNameTests
{
    [Theory]
    [InlineData("anna.meier@muster", "anna.meier", "muster")]
    [InlineData("  Anna.Meier@MUSTER ", "anna.meier", "muster")]
    [InlineData("a@b2", "a", "b2")]
    [InlineData("first_last-2@muster-ag", "first_last-2", "muster-ag")]
    [InlineData("ops@platform", "ops", "platform")]
    public void ValidNamesParseIntoLowerCaseParts(string value, string localName, string companyCode)
    {
        SignInName.TryParse(value, out var name).ShouldBeTrue();

        name.LocalName.ShouldBe(localName);
        name.CompanyCode.ShouldBe(companyCode);
        name.ToString().ShouldBe($"{localName}@{companyCode}");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("anna.meier")]
    [InlineData("@muster")]
    [InlineData("anna.meier@")]
    [InlineData(".anna@muster")]
    [InlineData("anna meier@muster")]
    [InlineData("anna@m")]
    [InlineData("anna@muster@other")]
    public void InvalidNamesAreRejected(string? value) => SignInName.TryParse(value, out _).ShouldBeFalse();

    [Fact]
    public void NameIsBuiltFromALocalNameAndACompanyCode()
    {
        SignInName.TryCreate("Anna.Meier", "muster", out var name).ShouldBeTrue();

        name.ToString().ShouldBe("anna.meier@muster");
    }
}
