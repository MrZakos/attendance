namespace Attendance.Application.Tests;

public sealed class PlainTextTests
{
    [Theory]
    [InlineData(0x07)]
    [InlineData(0x09)]
    [InlineData(0x0A)]
    [InlineData(0x0D)]
    [InlineData(0x85)]
    [InlineData(0x2028)]
    [InlineData(0x2029)]
    [InlineData(0x202A)]
    [InlineData(0x202E)]
    [InlineData(0x2066)]
    [InlineData(0x2069)]
    public void ControlsLineSeparatorsAndDirectionOverridesAreRefused(int code) =>
        PlainText.Clean(Around(code), 200).ShouldBeNull();

    [Theory]
    [InlineData(0xE9)]
    [InlineData(0x200C)]
    [InlineData(0x200D)]
    [InlineData(0x200E)]
    public void LettersJoinersAndMarksStay(int code) =>
        PlainText.Clean(Around(code), 200).ShouldBe(Around(code));

    [Theory]
    [InlineData(0xAD)]
    [InlineData(0x200B)]
    [InlineData(0x200C)]
    [InlineData(0x2060)]
    [InlineData(0xFEFF)]
    [InlineData(0x1D173)]
    [InlineData(0xE0001)]
    [InlineData(0xE0041)]
    public void InvisibleCharactersStayInNamesButNotInIdentifiers(int code)
    {
        PlainText.Clean(Around(code), 200).ShouldBe(Around(code));
        PlainText.CleanIdentifier(Around(code), 200).ShouldBeNull();
    }

    [Fact]
    public void AnOrdinaryIdentifierIsKeptTrimmed() =>
        PlainText.CleanIdentifier(" P-0042/A ", 50).ShouldBe("P-0042/A");

    [Theory]
    [InlineData(null, null)]
    [InlineData("   ", null)]
    [InlineData("  Anna ", "Anna")]
    [InlineData("Annabel", null)]
    public void TextIsTrimmedAndMeasured(string? text, string? kept) =>
        PlainText.Clean(text, 4).ShouldBe(kept);

    private static string Around(int code) => "Anna" + char.ConvertFromUtf32(code) + "Meier";
}
