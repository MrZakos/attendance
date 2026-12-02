using System.Text;

namespace Attendance.Api.Payroll;

public static class PayrollCsv
{
    public const string Format = "csv";
    public const string MediaType = "text/csv";
    public const string ContentType = "text/csv; charset=utf-8";

    public static byte[] Write(IReadOnlyList<PayrollRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        var text = new StringBuilder();
        Line(text, PayrollRow.Columns);
        foreach (var row in rows)
        {
            Line(text, [row.Kind, row.PersonnelNumber, row.DisplayName, row.DateText, row.StartText, row.EndText, row.HoursText, row.Flags]);
        }

        return [.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(text.ToString())];
    }

    private static void Line(StringBuilder text, IReadOnlyList<string> cells)
    {
        for (var index = 0; index < cells.Count; index++)
        {
            if (index > 0)
            {
                text.Append(',');
            }

            text.Append(Quoted(cells[index]));
        }

        text.Append("\r\n");
    }

    private static string Quoted(string cell) =>
        cell.AsSpan().IndexOfAny(",\"\r\n") < 0 ? cell : "\"" + cell.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
}
