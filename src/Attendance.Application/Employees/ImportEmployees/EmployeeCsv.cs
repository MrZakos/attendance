using System.Text;

namespace Attendance.Application.Employees.ImportEmployees;

public static class EmployeeCsv
{
    public const int MostRows = 500;
    private const int MostColumns = 4;
    private const char Quote = '"';
    private const char ByteOrderMark = '\uFEFF';
    private static readonly string[] Header = ["personnelNumber", "displayName", "localName", "team"];

    public static EmployeeCsvResult Parse(string? text)
    {
        var content = (text ?? string.Empty).TrimStart(ByteOrderMark);
        var reader = new Reader(content, SeparatorOf(content));
        if (reader.Read(MostRows + 2) is { } unterminatedAt)
        {
            return new EmployeeCsvMalformed(unterminatedAt, "unterminated-quote");
        }

        var rows = reader.Rows;
        if (rows.Count == 0)
        {
            return new EmployeeCsvMalformed(1, "empty");
        }

        if (!HeaderMatches(rows[0]))
        {
            return new EmployeeCsvMalformed(rows[0].Line, "header");
        }

        return rows.Count switch
        {
            1 => new EmployeeCsvMalformed(rows[0].Line, "empty"),
            > MostRows + 1 => new EmployeeCsvMalformed(rows[MostRows + 1].Line, "too-many-rows"),
            _ => new EmployeeCsvParsed([.. rows.Skip(1)]),
        };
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
            else if (!quoted && character is '\n' or '\r')
            {
                if (semicolons + commas > 0)
                {
                    break;
                }
            }
            else if (!quoted)
            {
                semicolons += character == ';' ? 1 : 0;
                commas += character == ',' ? 1 : 0;
            }
        }

        return semicolons > commas ? ';' : ',';
    }

    private static bool HeaderMatches(EmployeeCsvRow row) =>
        row.Fields.Count is 3 or 4
        && row.Fields.Select((name, index) => string.Equals(name.Trim(), Header[index], StringComparison.OrdinalIgnoreCase)).All(matches => matches);

    private sealed class Reader(string content, char separator)
    {
        private readonly List<string> _fields = [];
        private readonly StringBuilder _field = new();
        private int _line = 1;
        private int _start = 1;
        private bool _cutData;

        public List<EmployeeCsvRow> Rows { get; } = [];

        public int? Read(int limit)
        {
            var (quoted, quoteStart) = (false, 1);
            for (var index = 0; index < content.Length && Rows.Count < limit; index++)
            {
                var character = content[index];
                var lineBreak = character == '\n' || (character == '\r' && (index + 1 == content.Length || content[index + 1] != '\n'));
                if (quoted && character == Quote && index + 1 < content.Length && content[index + 1] == Quote)
                {
                    _field.Append(Quote);
                    index++;
                }
                else if (quoted)
                {
                    quoted = character != Quote;
                    if (quoted)
                    {
                        _field.Append(character);
                        _line += lineBreak ? 1 : 0;
                    }
                }
                else if (character == Quote && _field.Length == 0)
                {
                    (quoted, quoteStart) = (true, _line);
                }
                else if (character == separator)
                {
                    EndField();
                }
                else if (lineBreak)
                {
                    EndRow();
                    _line++;
                    _start = _line;
                }
                else if (character != '\r')
                {
                    _field.Append(character);
                }
            }

            if (quoted)
            {
                return quoteStart;
            }

            if (Rows.Count < limit)
            {
                EndRow();
            }

            return null;
        }

        private void EndField()
        {
            if (_fields.Count <= MostColumns)
            {
                _fields.Add(_field.ToString());
            }
            else
            {
                _cutData |= HasData(_field);
            }

            _field.Clear();
        }

        private void EndRow()
        {
            EndField();
            if (_cutData || !_fields.TrueForAll(string.IsNullOrWhiteSpace))
            {
                Rows.Add(new EmployeeCsvRow(_start, [.. _fields]));
            }

            _fields.Clear();
            _cutData = false;
        }

        private static bool HasData(StringBuilder field)
        {
            foreach (var chunk in field.GetChunks())
            {
                if (!chunk.Span.IsWhiteSpace())
                {
                    return true;
                }
            }

            return false;
        }
    }
}
