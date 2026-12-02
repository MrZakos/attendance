using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace Attendance.Api.Payroll;

public static class PayrollXlsx
{
    public const string Format = "xlsx";
    public const string MediaType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const string SheetName = "Payroll";

    private const uint HoursStyle = 1;
    private const uint TwoDecimals = 2;

    public static byte[] Write(IReadOnlyList<PayrollRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        using var stream = new MemoryStream();
        using (var document = SpreadsheetDocument.Create(stream, SpreadsheetDocumentType.Workbook))
        {
            var workbook = document.AddWorkbookPart();
            workbook.Workbook = new Workbook();
            workbook.AddNewPart<WorkbookStylesPart>().Stylesheet = Styles();
            var sheet = workbook.AddNewPart<WorksheetPart>();
            sheet.Worksheet = new Worksheet(Data(rows));
            workbook.Workbook.AppendChild(new Sheets(new Sheet { Id = workbook.GetIdOfPart(sheet), SheetId = 1, Name = SheetName }));
        }

        return stream.ToArray();
    }

    private static SheetData Data(IReadOnlyList<PayrollRow> rows)
    {
        var data = new SheetData(new Row(PayrollRow.Columns.Select(Text)));
        foreach (var row in rows)
        {
            data.AppendChild(
                new Row(
                    Text(row.Kind),
                    Text(row.PersonnelNumber),
                    Text(row.DisplayName),
                    Text(row.DateText),
                    Text(row.StartText),
                    Text(row.EndText),
                    Number(row.Hours),
                    Text(row.Flags)));
        }

        return data;
    }

    private static Cell Text(string value) => new(new InlineString(new Text(value))) { DataType = CellValues.InlineString };

    private static Cell Number(decimal value) => new(new CellValue(value)) { StyleIndex = HoursStyle };

    private static Stylesheet Styles() =>
        new(
            new Fonts(new Font(new FontSize { Val = 11 }, new FontName { Val = "Calibri" })) { Count = 1 },
            new Fills(new Fill(new PatternFill { PatternType = PatternValues.None }), new Fill(new PatternFill { PatternType = PatternValues.Gray125 })) { Count = 2 },
            new Borders(new Border()) { Count = 1 },
            new CellStyleFormats(new CellFormat()) { Count = 1 },
            new CellFormats(new CellFormat { FormatId = 0 }, new CellFormat { FormatId = 0, NumberFormatId = TwoDecimals, ApplyNumberFormat = true }) { Count = 2 });
}
