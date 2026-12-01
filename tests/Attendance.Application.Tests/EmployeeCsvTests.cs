using Attendance.Application.Employees.ImportEmployees;

namespace Attendance.Application.Tests;

public sealed class EmployeeCsvTests
{
    [Theory]
    [InlineData("personnelNumber,displayName,localName,team\nP-1,Anna Meier,anna,Kitchen\nP-2,Ben Huber,ben\n")]
    [InlineData("PersonnelNumber;DisplayName;LocalName;Team\r\nP-1;Anna Meier;anna;Kitchen\r\nP-2;Ben Huber;ben\r\n")]
    [InlineData("\uFEFF\r\npersonnelNumber;displayName;localName;team\r\nP-1;Anna Meier;anna;Kitchen\r\n\r\nP-2;Ben Huber;ben")]
    [InlineData("personnelNumber,displayName,localName,team\rP-1,Anna Meier,anna,Kitchen\rP-2,Ben Huber,ben")]
    public void EitherSeparatorEitherLineEndAndAByteOrderMarkAllRead(string text)
    {
        var rows = EmployeeCsv.Parse(text).ShouldBeOfType<EmployeeCsvParsed>().Rows;

        rows.Count.ShouldBe(2);
        rows[0].Fields.ShouldBe(["P-1", "Anna Meier", "anna", "Kitchen"]);
        rows[1].Fields.ShouldBe(["P-2", "Ben Huber", "ben"]);
    }

    [Fact]
    public void QuotedFieldsKeepSeparatorsQuotesAndLineNumbers()
    {
        var rows = EmployeeCsv.Parse("personnelNumber,displayName,localName\nP-1,\"Meier, Anna \"\"Annie\"\"\",anna\nP-2,\"Ben\nHuber\",ben\nP-3,Cara,cara")
            .ShouldBeOfType<EmployeeCsvParsed>().Rows;

        rows[0].Fields[1].ShouldBe("Meier, Anna \"Annie\"");
        rows[1].Fields[1].ShouldBe("Ben\nHuber");
        rows.Select(row => row.Line).ShouldBe([2, 3, 5]);
    }

    [Fact]
    public void DataPastTheFifthFieldKeepsItsRow() =>
        EmployeeCsv.Parse("personnelNumber,displayName,localName\n,,,,,Ben")
            .ShouldBeOfType<EmployeeCsvParsed>().Rows.ShouldHaveSingleItem().Fields.ShouldBe(["", "", "", "", ""]);

    [Fact]
    public void ExtraFieldsAreCutAtFive() =>
        EmployeeCsv.Parse("personnelNumber,displayName,localName\nP-1,Anna,anna,Kitchen,x,y,z")
            .ShouldBeOfType<EmployeeCsvParsed>().Rows.ShouldHaveSingleItem().Fields.Count.ShouldBe(5);

    [Theory]
    [InlineData("", 1, "empty")]
    [InlineData("\n\n\n", 1, "empty")]
    [InlineData("personnelNumber,displayName,localName\n", 1, "empty")]
    [InlineData("personnelNumber,displayName,localName\n,,,,,,,\n", 1, "empty")]
    [InlineData("P-1,Anna,anna", 1, "header")]
    [InlineData("Personalnummer;Name;Benutzername\nP-1;Anna;anna", 1, "header")]
    [InlineData("personnelNumber,name,localName\nP-1,Anna,anna", 1, "header")]
    [InlineData("personnelNumber,displayName,localName\nP-1,Anna,anna\nP-2,\"Ben,ben", 3, "unterminated-quote")]
    public void AFileThatCannotBeReadIsRefusedWhole(string text, int line, string code)
    {
        var malformed = EmployeeCsv.Parse(text).ShouldBeOfType<EmployeeCsvMalformed>();

        malformed.Line.ShouldBe(line);
        malformed.Code.ShouldBe(code);
    }

    [Fact]
    public void AtMostFiveHundredRowsAreRead()
    {
        var rows = "personnelNumber,displayName,localName\n"
            + string.Join('\n', Enumerable.Range(1, EmployeeCsv.MostRows + 1).Select(number => $"P-{number},Name {number},person{number}"));

        var malformed = EmployeeCsv.Parse(rows).ShouldBeOfType<EmployeeCsvMalformed>();

        malformed.Code.ShouldBe("too-many-rows");
        malformed.Line.ShouldBe(EmployeeCsv.MostRows + 2);
        EmployeeCsv.Parse(rows[..rows.LastIndexOf('\n')]).ShouldBeOfType<EmployeeCsvParsed>().Rows.Count.ShouldBe(EmployeeCsv.MostRows);
    }
}
