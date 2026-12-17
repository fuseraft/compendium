using Compendium.Ingest.Extractors;

namespace Compendium.Ingest.Tests.Extractors;

public class DataMapExtractorTests
{
    private const string Header =
        "Int Name,Record Type,SRC DB,SRC Schema,SRC Table,SRC Column,DST DB,DST Schema,DST Table,DST Column,Details";

    [Fact]
    public void GroupsRowsIntoOneConceptPerIntegration()
    {
        var record = Assert.Single(Extract(
            Header + "\n" +
            "Job1,1-High-Level Overview,,,,,,,,,Moves data\n" +
            "Job1,2-Field Mapping,Db,dbo,T,C,N/A,,,Out,\"to csv, daily\"\n"));

        Assert.Equal("Job1", record.Title);
        Assert.Equal(
            "Moves data\n\n**Field Mappings:**\n\n| Source | Destination | Details |\n|--------|-------------|---------|\n" +
            "| Db.dbo.T.C | Out | to csv, daily |\n\n**Source Systems:**\n\n- Db\n\n**Destination Systems:**\n\n- File (CSV)",
            record.Text.ReplaceLineEndings("\n"));
        Assert.Equal("Db", record.Metadata["source_systems"]);
        Assert.Equal("1", record.Metadata["field_count"]);
    }

    [Fact]
    public void HeadersMatchInAnyCase()
    {
        var record = Assert.Single(Extract(
            "int name,record type,src column,dst column,details\nJob1,1-High-Level Overview,,,Moves data\n"));

        Assert.Equal("Moves data", record.Text);
    }

    [Fact]
    public void OnlyTheRequiredColumnsHaveToBeThere()
    {
        var record = Assert.Single(Extract("Int Name,Record Type,SRC Column,DST Column\nJob1,2-Field Mapping,C,D\n"));

        Assert.Contains("| C | D |  |", record.Text);
    }

    [Fact]
    public void ShortRowReadsMissingFieldsAsNA()
    {
        var record = Assert.Single(Extract("Int Name,Record Type,SRC Column,DST Column,Details\nJob1,2-Field Mapping,C\n"));

        Assert.Contains("| C | N/A |  |", record.Text);
    }

    [Fact]
    public void FileWithoutTheRequiredColumnsGivesNothing()
    {
        Assert.Empty(Extract("Name,Owner\nA,T\n"));
    }

    [Fact]
    public void SmartCsvSendsDataMapsHereAndOtherFilesToTheRowExtractor()
    {
        Assert.Equal("Job1", Assert.Single(Extract(Header + "\nJob1,1-High-Level Overview,,,,,,,,,x\n", smart: true)).Title);
        Assert.Equal(["A", "B"], Extract("Name,Owner\nA,T\nB,U\n", smart: true).Select(r => r.Title));
    }

    private static IReadOnlyList<ExtractedRecord> Extract(string content, bool smart = false)
    {
        var path = Path.GetTempFileName();
        File.WriteAllText(path, content);
        try
        {
            return smart ? new SmartCsvExtractor().Extract(path) : new DataMapExtractor().Extract(path);
        }
        finally
        {
            File.Delete(path);
        }
    }
}

public class SmartXlsxDataMapTests
{
    [Fact]
    public void SpreadsheetDataMapKeepsBlankCellsInPlace()
    {
        var path = Path.Combine(Path.GetTempPath(), $"datamap-{Guid.NewGuid()}.xlsx");
        using (var workbook = new ClosedXML.Excel.XLWorkbook())
        {
            var sheet = workbook.AddWorksheet("Map");
            string[] header = ["Int Name", "Record Type", "SRC DB", "SRC Schema", "SRC Table", "SRC Column", "DST DB", "DST Schema", "DST Table", "DST Column", "Details"];
            for (var i = 0; i < header.Length; i++) sheet.Cell(1, i + 1).Value = header[i];
            sheet.Cell(2, 1).Value = "Job1";
            sheet.Cell(2, 2).Value = "2-Field Mapping";
            sheet.Cell(2, 6).Value = "C";
            sheet.Cell(2, 10).Value = "Out";
            sheet.Cell(2, 11).Value = "line one\r\nsent \"by\" sftp";
            workbook.SaveAs(path);
        }

        try
        {
            var record = Assert.Single(new SmartXlsxExtractor().Extract(path));

            Assert.Contains("| C | Out | line one sent \"by\" sftp |", record.Text);
            Assert.Equal("File (SFTP)", record.Metadata["destination_systems"]);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
