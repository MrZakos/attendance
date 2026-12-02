using System.Globalization;
using Attendance.Api.Payroll;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using DocumentFormat.OpenXml.Validation;

namespace Attendance.Api.Tests;

public sealed class PayrollXlsxTests
{
    [Fact]
    public void TheWorkbookIsValidAndHoldsTheSampleOnOneSheet()
    {
        var rows = PayrollSample.For(new DateOnly(2026, 11, 1));
        using var stream = new MemoryStream(PayrollXlsx.Write(rows));
        using var document = SpreadsheetDocument.Open(stream, false);

        var errors = new OpenXmlValidator().Validate(document, TestContext.Current.CancellationToken).Select(error => error.Description).ToList();

        errors.ShouldBeEmpty(string.Join(" | ", errors));
        var workbook = document.WorkbookPart!;
        workbook.Workbook!.Sheets!.Elements<Sheet>().Select(sheet => sheet.Name!.Value).ShouldBe([PayrollXlsx.SheetName]);
        var lines = workbook.WorksheetParts.Single().Worksheet!.GetFirstChild<SheetData>()!.Elements<Row>().ToList();
        lines.Count.ShouldBe(rows.Count + 1);
        lines[0].Elements<Cell>().Select(TextOf).ShouldBe(PayrollRow.Columns);
        for (var index = 0; index < rows.Count; index++)
        {
            var cells = lines[index + 1].Elements<Cell>().ToList();
            cells.Select(TextOf).ShouldBe([rows[index].Kind, rows[index].PersonnelNumber, rows[index].DisplayName, rows[index].DateText, rows[index].StartText, rows[index].EndText, null, rows[index].Flags]);
            cells[6].DataType.ShouldBeNull();
            cells[6].StyleIndex!.Value.ShouldBe(1u);
            decimal.Parse(cells[6].CellValue!.Text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture).ShouldBe(rows[index].Hours);
        }
    }

    [Fact]
    public void TheHoursFormatShowsTwoDecimals()
    {
        using var stream = new MemoryStream(PayrollXlsx.Write(PayrollSample.For(new DateOnly(2026, 11, 1))));
        using var document = SpreadsheetDocument.Open(stream, false);

        var formats = document.WorkbookPart!.WorkbookStylesPart!.Stylesheet!.CellFormats!.Elements<CellFormat>().ToList();

        formats[1].NumberFormatId!.Value.ShouldBe(2u);
        formats[1].ApplyNumberFormat!.Value.ShouldBeTrue();
    }

    private static string? TextOf(Cell cell) => cell.DataType?.Value == CellValues.InlineString ? cell.InlineString!.Text!.Text : null;
}
