using System.Text;

namespace Attendance.Application.Employees.ImportEmployees;

public static class EmployeeCsv
{
    public const int MostRows = 500;
    private const char Quote = '"';
    private static readonly string[] Header = ["personnelNumber", "displayName", "localName", "team"];

    public static EmployeeCsvResult Parse(string? text)
    {
        var content = (text ?? string.Empty).TrimStart('﻿');
        var (records, unterminatedAt) = Records(content, SeparatorOf(content));
        if (unterminatedAt is { } line)
        {
            return new EmployeeCsvMalformed(line, "unterminated-quote");
        }

        var rows = records.Where(row => !row.Fields.All(string.IsNullOrWhiteSpace)).ToList();
        if (rows.Count > 0 && IsHeader(rows[0]))
        {
            if (!HeaderMatches(rows[0]))
            {
                return new EmployeeCsvMalformed(rows[0].Line, "header");
            }

            rows.RemoveAt(0);
        }

        if (rows.Count == 0)
        {
            return new EmployeeCsvMalformed(1, "empty");
        }

        return rows.Count > MostRows
            ? new EmployeeCsvMalformed(rows[MostRows].Line, "too-many-rows")
            : new EmployeeCsvParsed(rows);
    }

    private static (List<EmployeeCsvRow> Rows, int? UnterminatedAt) Records(string content, char separator)
    {
        var rows = new List<EmployeeCsvRow>();
        var fields = new List<string>();
        var field = new StringBuilder();
        var (line, start, quoteStart, quoted) = (1, 1, 1, false);
        for (var index = 0; index < content.Length; index++)
        {
            var character = content[index];
            if (quoted)
            {
                if (character != Quote)
                {
                    line += character == '\n' ? 1 : 0;
                    field.Append(character);
                }
                else if (index + 1 < content.Length && content[index + 1] == Quote)
                {
                    field.Append(Quote);
                    index++;
                }
                else
                {
                    quoted = false;
                }
            }
            else if (character == Quote && field.Length == 0)
            {
                (quoted, quoteStart) = (true, line);
            }
            else if (character == separator)
            {
                EndField(fields, field);
            }
            else if (character == '\n')
            {
                EndField(fields, field);
                rows.Add(new EmployeeCsvRow(start, [.. fields]));
                fields.Clear();
                line++;
                start = line;
            }
            else if (character != '\r')
            {
                field.Append(character);
            }
        }

        if (quoted)
        {
            return (rows, quoteStart);
        }

        if (field.Length > 0 || fields.Count > 0)
        {
            EndField(fields, field);
            rows.Add(new EmployeeCsvRow(start, [.. fields]));
        }

        return (rows, null);
    }

    private static void EndField(List<string> fields, StringBuilder field)
    {
        fields.Add(field.ToString());
        field.Clear();
    }

    private static char SeparatorOf(string content)
    {
        var (semicolons, commas, quoted) = (0, 0, false);
        foreach (var character in content)
        {
            if (character == Quote)
            {
                quoted = !quoted;
            }
            else if (!quoted && character == '\n')
            {
                break;
            }
            else if (!quoted)
            {
                semicolons += character == ';' ? 1 : 0;
                commas += character == ',' ? 1 : 0;
            }
        }

        return semicolons > commas ? ';' : ',';
    }

    private static bool IsHeader(EmployeeCsvRow row) =>
        string.Equals(row.Fields[0].Trim(), Header[0], StringComparison.OrdinalIgnoreCase);

    private static bool HeaderMatches(EmployeeCsvRow row) =>
        row.Fields.Count is 3 or 4
        && row.Fields.Select((name, index) => string.Equals(name.Trim(), Header[index], StringComparison.OrdinalIgnoreCase)).All(matches => matches);
}
