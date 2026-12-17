using Compendium.Ingest.Extractors;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

namespace Compendium.Ingest.Tests.Extractors;

public class DocxExtractorTests
{
    [Fact]
    public void ExtractsParagraphTextAsSingleRecord()
    {
        var path = Path.GetTempFileName() + ".docx";
        WriteFixtureDocx(path, "First paragraph.", "Second paragraph.");
        try
        {
            var records = new DocxExtractor().Extract(path);

            Assert.Single(records);
            Assert.Contains("First paragraph.", records[0].Text);
            Assert.Contains("Second paragraph.", records[0].Text);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ReadsTablesAndContentControlsInOrder()
    {
        var path = Path.GetTempFileName() + ".docx";
        using (var document = WordprocessingDocument.Create(path, WordprocessingDocumentType.Document))
        {
            var mainPart = document.AddMainDocumentPart();
            mainPart.Document = new Document(new Body(
                new Paragraph(new Run(new Text("Before."))),
                new Table(
                    new TableRow(Cell("System"), Cell("Owner")),
                    new TableRow(Cell("Billing"), Cell("Team A"))),
                new SdtBlock(new SdtContentBlock(new Paragraph(new Run(new Text("In a control."))))),
                new Paragraph(new Run(new Text("After.")))));
        }

        try
        {
            var record = Assert.Single(new DocxExtractor().Extract(path));

            Assert.Equal(
                "Before.\n\n| System | Owner |\n| --- | --- |\n| Billing | Team A |\n\nIn a control.\n\nAfter.",
                record.Text);
        }
        finally
        {
            File.Delete(path);
        }

        static TableCell Cell(string text) => new(new Paragraph(new Run(new Text(text))));
    }

    private static void WriteFixtureDocx(string path, params string[] paragraphs)
    {
        using var document = WordprocessingDocument.Create(path, WordprocessingDocumentType.Document);
        var mainPart = document.AddMainDocumentPart();
        mainPart.Document = new Document();
        var body = mainPart.Document.AppendChild(new Body());

        foreach (var text in paragraphs)
        {
            body.AppendChild(new Paragraph(new Run(new Text(text))));
        }

        mainPart.Document.Save();
    }
}
