using Attendance.Application.Employees;

namespace Attendance.Application.Tests;

public sealed class PersonnelNumbersTests
{
    [Theory]
    [InlineData(" P-0042/A ", "P-0042/A")]
    [InlineData("4711", "4711")]
    [InlineData("zrh_7.12", "zrh_7.12")]
    public void LettersDigitsAndFourMarksAreKeptTrimmed(string number, string kept) =>
        PersonnelNumbers.Clean(number).ShouldBe(kept);

    [Theory]
    [InlineData(0x0A)]
    [InlineData(0x20)]
    [InlineData(0x2B)]
    [InlineData(0xA0)]
    [InlineData(0xE9)]
    [InlineData(0x420)]
    [InlineData(0x2010)]
    [InlineData(0x2013)]
    [InlineData(0x200B)]
    [InlineData(0x3164)]
    [InlineData(0xFE0F)]
    [InlineData(0xE0041)]
    public void AnyOtherCharacterIsRefused(int code) =>
        PersonnelNumbers.Clean("P" + char.ConvertFromUtf32(code) + "1").ShouldBeNull();

    [Theory]
    [InlineData("-")]
    [InlineData("--")]
    [InlineData("./_")]
    public void ANumberNeedsALetterOrADigit(string number) =>
        PersonnelNumbers.Clean(number).ShouldBeNull();

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public void ANumberIsRequired(string? number) =>
        PersonnelNumbers.Clean(number).ShouldBeNull();

    [Fact]
    public void ANumberHasAtMostFiftyCharacters()
    {
        PersonnelNumbers.Clean(new string('7', PersonnelNumbers.Longest)).ShouldNotBeNull();
        PersonnelNumbers.Clean(new string('7', PersonnelNumbers.Longest + 1)).ShouldBeNull();
    }
}
