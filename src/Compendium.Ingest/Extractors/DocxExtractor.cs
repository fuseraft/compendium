using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

namespace Compendium.Ingest.Extractors;

public sealed class DocxExtractor : IDocumentExtractor
{
    public IReadOnlyList<ExtractedRecord> Extract(string filePath)
    {
        using var document = WordprocessingDocument.Open(filePath, isEditable: false);
        var body = document.MainDocumentPart?.Document?.Body;
        var title = Path.GetFileNameWithoutExtension(filePath);

        var sb = new StringBuilder();
        if (body is not null)
        {
            AppendBlocks(body, sb);
        }

        return [new ExtractedRecord(title, sb.ToString().TrimEnd('\n'), new Dictionary<string, string>())];
    }

    // Paragraphs in order, each its own markdown paragraph; tables as markdown tables; content controls' contents.
    private static void AppendBlocks(OpenXmlElement container, StringBuilder sb)
    {
        foreach (var element in container.ChildElements)
        {
            switch (element)
            {
                case Paragraph paragraph when paragraph.InnerText.Trim().Length > 0:
                    sb.Append(paragraph.InnerText.Trim()).Append("\n\n");
                    break;
                case Table table:
                    var rows = table.Elements<TableRow>()
                        .Select(row => (IReadOnlyList<string>)row.Elements<TableCell>()
                            .Select(c => string.Join(" ", c.Descendants<Paragraph>().Select(p => p.InnerText).Where(t => t.Length > 0)))
                            .ToList())
                        .ToList();
                    sb.Append(MarkdownTable.From(rows)).Append("\n\n");
                    break;
                case SdtBlock sdt when sdt.SdtContentBlock is { } content:
                    AppendBlocks(content, sb);
                    break;
            }
        }
    }
}
