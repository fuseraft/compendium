namespace Compendium.Ingest.Extractors;

// One record per page: its readable text, titled by its <title>.
public sealed class HtmlExtractor : IDocumentExtractor
{
    public IReadOnlyList<ExtractedRecord> Extract(string filePath)
    {
        var (title, text) = HtmlText.Convert(File.ReadAllText(filePath));
        var name = string.IsNullOrWhiteSpace(title) ? Path.GetFileNameWithoutExtension(filePath) : title;
        return [new ExtractedRecord(name, text, new Dictionary<string, string>())];
    }
}
