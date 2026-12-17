using System.Text;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Presentation;
using D = DocumentFormat.OpenXml.Drawing;

namespace Compendium.Ingest.Extractors;

// One record per presentation: each slide's title and text in the order the deck shows them, then its speaker notes.
public sealed class PptxExtractor : IDocumentExtractor
{
    public IReadOnlyList<ExtractedRecord> Extract(string filePath)
    {
        using var document = PresentationDocument.Open(filePath, isEditable: false);
        var part = document.PresentationPart;
        var slideIds = part?.Presentation?.SlideIdList?.Elements<SlideId>().ToList() ?? [];

        var sb = new StringBuilder();
        var number = 0;
        foreach (var slideId in slideIds)
        {
            if (slideId.RelationshipId?.Value is not { } rel || part!.GetPartById(rel) is not SlidePart slidePart)
            {
                continue;
            }

            number++;
            var shapes = slidePart.Slide?.Descendants<Shape>().ToList() ?? [];
            var titleShape = shapes.FirstOrDefault(s => IsPlaceholder(s, PlaceholderValues.Title, PlaceholderValues.CenteredTitle));
            var title = titleShape is null ? "" : Paragraphs(titleShape).FirstOrDefault() ?? "";

            sb.AppendLine(title.Length > 0 ? $"## Slide {number}: {title}" : $"## Slide {number}");
            sb.AppendLine();

            // Text in shapes and in table cells, skipping the title already used as the heading.
            var body = (slidePart.Slide?.Descendants<D.Paragraph>() ?? [])
                .Where(p => titleShape is null || !p.Ancestors<Shape>().Contains(titleShape))
                .Select(Text)
                .Where(t => t.Length > 0);
            // Each paragraph its own markdown paragraph, so the slide's lines don't run together.
            foreach (var line in body)
            {
                sb.AppendLine(line);
                sb.AppendLine();
            }

            // Everything on the notes page but its slide number, header, footer, date and slide picture: a deck
            // made without layouts has no body placeholder to look for.
            var notes = (slidePart.NotesSlidePart?.NotesSlide?.Descendants<Shape>() ?? [])
                .Where(s => !IsPlaceholder(s, PlaceholderValues.SlideNumber, PlaceholderValues.Header,
                    PlaceholderValues.Footer, PlaceholderValues.DateAndTime, PlaceholderValues.SlideImage))
                .SelectMany(Paragraphs)
                .ToList();
            if (notes.Count > 0)
            {
                sb.AppendLine("Notes: " + string.Join("\n\n", notes));
                sb.AppendLine();
            }
        }

        var metadata = new Dictionary<string, string> { ["slide_count"] = number.ToString() };
        return [new ExtractedRecord(Path.GetFileNameWithoutExtension(filePath), sb.ToString().Trim(), metadata)];
    }

    private static bool IsPlaceholder(Shape shape, params PlaceholderValues[] types)
    {
        var placeholder = shape.NonVisualShapeProperties?.ApplicationNonVisualDrawingProperties?.PlaceholderShape;
        if (placeholder is null)
        {
            return false;
        }

        // A placeholder without a type is a body placeholder.
        var type = placeholder.Type?.Value ?? PlaceholderValues.Body;
        return types.Contains(type);
    }

    private static IEnumerable<string> Paragraphs(Shape shape) =>
        shape.Descendants<D.Paragraph>().Select(Text).Where(t => t.Length > 0);

    // A paragraph's runs joined as written; a line break inside it becomes a space.
    private static string Text(D.Paragraph paragraph) =>
        string.Concat(paragraph.Descendants().Select(e => e switch
        {
            D.Text t => t.Text,
            D.Break => " ",
            _ => "",
        })).Trim();
}
