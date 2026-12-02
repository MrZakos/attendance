using Attendance.Api.Payroll;

namespace Attendance.Api.Tests;

public sealed class PayrollMonthsTests
{
    [Theory]
    [InlineData("2000-01", 2000, 1)]
    [InlineData("2026-11", 2026, 11)]
    [InlineData("2999-12", 2999, 12)]
    public void AMonthWithinTheYearsIsRead(string text, int year, int month)
    {
        PayrollMonths.TryParse(text, out var first).ShouldBeTrue();

        first.ShouldBe(new DateOnly(year, month, 1));
        PayrollMonths.Text(first).ShouldBe(text);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1999-12")]
    [InlineData("3000-01")]
    [InlineData("2026-1")]
    [InlineData("2026-13")]
    [InlineData("2026-00")]
    [InlineData("2026-11 ")]
    [InlineData(" 2026-11")]
    [InlineData("2026- 1")]
    [InlineData("-026-11")]
    [InlineData("2026/11")]
    [InlineData("2026-1a")]
    [InlineData("２０２６-11")]
    public void AnythingElseIsRefused(string? text) => PayrollMonths.TryParse(text, out _).ShouldBeFalse();

    [Theory]
    [InlineData(1999, false)]
    [InlineData(2000, true)]
    [InlineData(2999, true)]
    [InlineData(3000, false)]
    public void YearsKeepToTheAuditBounds(int year, bool allowed) => PayrollMonths.IsYear(year).ShouldBe(allowed);
}
