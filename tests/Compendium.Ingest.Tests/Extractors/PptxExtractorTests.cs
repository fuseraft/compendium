using Compendium.Ingest.Extractors;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Presentation;
using D = DocumentFormat.OpenXml.Drawing;

namespace Compendium.Ingest.Tests.Extractors;

public class PptxExtractorTests
{
    [Fact]
    public void ReadsSlidesInDeckOrderWithTitlesAndNotes()
    {
        var path = Path.GetTempFileName() + ".pptx";
        using (var document = PresentationDocument.Create(path, PresentationDocumentType.Presentation))
        {
            var part = document.AddPresentationPart();
            part.Presentation = new Presentation();
            // Added first but shown second, so order must come from the slide list, not the parts.
            var second = AddSlide(part, "Rollout", ["Phase one", "Phase two"], notes: "Mention the freeze.");
            var first = AddSlide(part, "Billing overview", ["Handles invoices"], notes: null, boldWord: true);
            part.Presentation.SlideIdList = new SlideIdList(
                new SlideId { Id = 256U, RelationshipId = part.GetIdOfPart(first) },
                new SlideId { Id = 257U, RelationshipId = part.GetIdOfPart(second) });
        }

        try
        {
            var record = Assert.Single(new PptxExtractor().Extract(path));

            Assert.Equal(
                "## Slide 1: Billing overview\n\nHandles invoices\n\n" +
                "## Slide 2: Rollout\n\nPhase one\n\nPhase two\n\nNotes: Mention the freeze.",
                record.Text.ReplaceLineEndings("\n"));
            Assert.Equal("2", record.Metadata["slide_count"]);
        }
        finally
        {
            File.Delete(path);
        }
    }

    // Decks made without layouts (LibreOffice can write them) have no placeholders at all.
    [Fact]
    public void ReadsNotesWithoutPlaceholders()
    {
        var path = Path.GetTempFileName() + ".pptx";
        using (var document = PresentationDocument.Create(path, PresentationDocumentType.Presentation))
        {
            var part = document.AddPresentationPart();
            part.Presentation = new Presentation();
            var slidePart = part.AddNewPart<SlidePart>();
            slidePart.Slide = new Slide(new CommonSlideData(new ShapeTree(Plain(1, "Status"))));
            var notesPart = slidePart.AddNewPart<NotesSlidePart>();
            notesPart.NotesSlide = new NotesSlide(new CommonSlideData(new ShapeTree(Plain(2, "Say it slowly."))));
            part.Presentation.SlideIdList = new SlideIdList(new SlideId { Id = 256U, RelationshipId = part.GetIdOfPart(slidePart) });
        }

        try
        {
            Assert.Equal("## Slide 1\n\nStatus\n\nNotes: Say it slowly.", Assert.Single(new PptxExtractor().Extract(path)).Text.ReplaceLineEndings("\n"));
        }
        finally
        {
            File.Delete(path);
        }

        static Shape Plain(uint id, string text) => new(
            new NonVisualShapeProperties(
                new NonVisualDrawingProperties { Id = id, Name = $"Shape {id}" },
                new NonVisualShapeDrawingProperties(),
                new ApplicationNonVisualDrawingProperties()),
            new ShapeProperties(),
            new TextBody(new D.BodyProperties(), new D.Paragraph(new D.Run(new D.Text(text)))));
    }

    private static SlidePart AddSlide(PresentationPart part, string title, string[] lines, string? notes, bool boldWord = false)
    {
        var slidePart = part.AddNewPart<SlidePart>();
        var tree = new ShapeTree(
            Placeholder(1, PlaceholderValues.Title, [title]),
            Placeholder(2, null, lines, boldWord));
        slidePart.Slide = new Slide(new CommonSlideData(tree));

        if (notes is not null)
        {
            var notesPart = slidePart.AddNewPart<NotesSlidePart>();
            notesPart.NotesSlide = new NotesSlide(new CommonSlideData(new ShapeTree(
                Placeholder(3, PlaceholderValues.SlideNumber, ["2"]),
                Placeholder(4, PlaceholderValues.Body, [notes]),
                Placeholder(5, PlaceholderValues.Footer, ["Confidential"]))));
        }

        return slidePart;
    }

    private static Shape Placeholder(uint id, PlaceholderValues? type, string[] paragraphs, bool splitRuns = false)
    {
        var placeholder = new PlaceholderShape();
        if (type is { } t)
        {
            placeholder.Type = t;
        }

        var body = new TextBody(new D.BodyProperties());
        foreach (var text in paragraphs)
        {
            // A word in its own run (as bold text is) must stay on the paragraph's line.
            var runs = splitRuns && text.Contains(' ')
                ? text.Split(' ', 2) is var p ? new OpenXmlElement[] { Run(p[0] + " "), Run(p[1]) } : []
                : [Run(text)];
            body.Append(new D.Paragraph(runs));
        }

        return new Shape(
            new NonVisualShapeProperties(
                new NonVisualDrawingProperties { Id = id, Name = $"Shape {id}" },
                new NonVisualShapeDrawingProperties(),
                new ApplicationNonVisualDrawingProperties(placeholder)),
            new ShapeProperties(),
            body);

        static D.Run Run(string text) => new(new D.Text(text));
    }
}
