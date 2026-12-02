using System.Globalization;
using System.Text;
using Attendance.Api.Payroll;

namespace Attendance.Api.Tests;

public sealed class PayrollCsvTests
{
    [Fact]
    public void TheFileIsUtf8WithAByteOrderMarkAndCrlfLines()
    {
        var bytes = PayrollCsv.Write(PayrollSample.For(new DateOnly(2026, 11, 1)));

        bytes.Take(3).ShouldBe(Encoding.UTF8.Preamble.ToArray());
        var text = Encoding.UTF8.GetString(bytes.AsSpan(3));
        text.Replace("\r\n", string.Empty, StringComparison.Ordinal).ShouldNotContain('\n');
        text.Replace("\r\n", string.Empty, StringComparison.Ordinal).ShouldNotContain('\r');
        var lines = text.Split("\r\n");
        lines[0].ShouldBe("kind,personnelNumber,displayName,date,start,end,hours,flags");
        lines[1].ShouldBe("shift,SAMPLE-001,Anna Muster,2026-11-02,08:00,12:00,4.00,");
        lines[3].ShouldBe("day,SAMPLE-001,Anna Muster,2026-11-02,,,8.00,");
        lines[^1].ShouldBeEmpty();
        lines.Length.ShouldBe(PayrollSample.For(new DateOnly(2026, 11, 1)).Count + 2);
    }

    [Fact]
    public void CellsWithSeparatorsQuotesOrLineBreaksAreQuoted()
    {
        var row = new PayrollRow("shift", "P-1", "Muster, \"Anna\"", new DateOnly(2026, 11, 2), new TimeOnly(8, 0), new TimeOnly(9, 0), 1m, "a\rb\nc");

        var text = Encoding.UTF8.GetString(PayrollCsv.Write([row]).AsSpan(3));

        text.Split("\r\n")[1].ShouldBe("shift,P-1,\"Muster, \"\"Anna\"\"\",2026-11-02,08:00,09:00,1.00,\"a\rb\nc\"");
    }

    [Fact]
    public void NumbersAndDatesIgnoreTheCurrentCulture()
    {
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");

            var text = Encoding.UTF8.GetString(PayrollCsv.Write(PayrollSample.For(new DateOnly(2026, 11, 1))).AsSpan(3));

            text.ShouldContain(",2026-11-02,07:30,16:00,8.50,");
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }
}
