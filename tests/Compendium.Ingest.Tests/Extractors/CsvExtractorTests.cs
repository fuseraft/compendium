using Compendium.Ingest.Extractors;

namespace Compendium.Ingest.Tests.Extractors;

public class CsvExtractorTests
{
    [Fact]
    public void OneRecordPerRowWithColumnsAsMetadata()
    {
        var path = Path.GetTempFileName();
        File.WriteAllText(path, "Name,Owner,Description\nWidget,Team A,\"Handles, widgets\"\nGadget,Team B,Simple");
        try
        {
            var records = new CsvExtractor().Extract(path);

            Assert.Equal(2, records.Count);
            Assert.Equal("Widget", records[0].Title);
            Assert.Equal("Team A", records[0].Metadata["Owner"]);
            Assert.Equal("Handles, widgets", records[0].Metadata["Description"]);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void FallsBackToRowNumberWhenNoTitleColumn()
    {
        var path = Path.GetTempFileName();
        File.WriteAllText(path, "Col1,Col2\nA,B");
        try
        {
            var records = new CsvExtractor().Extract(path);

            Assert.Single(records);
            Assert.Contains("row 1", records[0].Title);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void QuotedFieldsKeepLineBreaksAndEscapedQuotes()
    {
        var records = Extract("Name,Notes\nA,\"line1\nline2\"\nB,\"say \"\"hi\"\"\"\n");

        Assert.Equal("line1\nline2", records[0].Metadata["Notes"]);
        Assert.Equal("say \"hi\"", records[1].Metadata["Notes"]);
    }

    [Fact]
    public void ReadsABomAndWindowsLineEndings()
    {
        var records = Extract("\uFEFFName,Owner\r\nA,T\r\nB,U\r\n");

        Assert.Equal(["A", "B"], records.Select(r => r.Title));
        Assert.Equal("T", records[0].Metadata["Owner"]);
    }

    [Fact]
    public void ShortRowReadsMissingFieldsAsEmpty()
    {
        var records = Extract("Name,Owner,Desc\nA,T\nB,U,V\n");

        Assert.Equal("", records[0].Metadata["Desc"]);
        Assert.Equal("V", records[1].Metadata["Desc"]);
    }

    [Fact]
    public void LongRowIgnoresExtraFields()
    {
        var record = Assert.Single(Extract("Name,Owner\nA,T,extra\n"));

        Assert.Equal("Name: A\nOwner: T", record.Text);
    }

    [Fact]
    public void StrayQuoteIsKeptAsText()
    {
        var records = Extract("Name,Size\nPipe,5\" wide\nB,U\n");

        Assert.Equal("5\" wide", records[0].Metadata["Size"]);
        Assert.Equal("B", records[1].Title);
    }

    [Fact]
    public void UnclosedQuoteFailsTheFile()
    {
        var ex = Assert.Throws<InvalidDataException>(() => Extract("Name,Owner\nA,\"Team\nB,U\n"));

        Assert.Contains("never closed", ex.Message);
    }

    [Fact]
    public void SkipsBlankLines()
    {
        Assert.Equal(["A", "B"], Extract("Name,Owner\n\nA,T\n\n\nB,U\n").Select(r => r.Title));
    }

    [Fact]
    public void SplitsOnCommasOnly()
    {
        var record = Assert.Single(Extract("Name;Owner\nA;T\n"));

        Assert.Equal("A;T", record.Metadata["Name;Owner"]);
    }

    [Fact]
    public void BackslashesAreLiteral()
    {
        var records = Extract("Name,Path\nA,C:\\temp\\x\nB,\"C:\\\"\n");

        Assert.Equal("C:\\temp\\x", records[0].Metadata["Path"]);
        Assert.Equal("C:\\", records[1].Metadata["Path"]);
    }

    [Fact]
    public void RepeatedHeaderKeepsEachValueInTheText()
    {
        var record = Assert.Single(Extract("Name,Name\nA,B\n"));

        Assert.Equal("Name: A\nName: B", record.Text);
        Assert.Equal("A", record.Metadata["Name"]);
    }

    [Fact]
    public void HeaderOnlyGivesNoRecords()
    {
        Assert.Empty(Extract("Name,Owner\n"));
    }

    [Fact]
    public void EmptyFileFails()
    {
        Assert.Throws<InvalidDataException>(() => Extract(""));
    }

    private static IReadOnlyList<ExtractedRecord> Extract(string content)
    {
        var path = Path.GetTempFileName();
        File.WriteAllText(path, content);
        try
        {
            return new CsvExtractor().Extract(path);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
