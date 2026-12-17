namespace Compendium.Ingest.Extractors;

// One record per row — CsvHelper (not a hand-rolled split) so embedded
// commas/newlines in quoted fields are handled correctly.
public sealed class CsvExtractor : IDocumentExtractor
{
    private static readonly string[] TitleHeaders = ["Name", "Title", "name", "title"];

    public IReadOnlyList<ExtractedRecord> Extract(string filePath)
    {
        using var csv = CsvFile.Open(filePath);
        var headers = csv.Headers;

        var records = new List<ExtractedRecord>();
        var rowNumber = 1;
        while (csv.Read())
        {
            // By position, so a repeated header keeps its own value; a short row's missing fields are empty.
            var values = headers.Select((_, i) => csv.GetStringOrNull(i) ?? "").ToArray();
            var metadata = new Dictionary<string, string>();
            for (var i = 0; i < headers.Count; i++)
            {
                metadata.TryAdd(headers[i], values[i]);
            }

            var title = TitleHeaders
                .Select(h => metadata.GetValueOrDefault(h))
                .FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))
                ?? $"{Path.GetFileNameWithoutExtension(filePath)} row {rowNumber}";

            var text = string.Join("\n", headers.Select((h, i) => $"{h}: {values[i]}"));
            records.Add(new ExtractedRecord(title, text, metadata));
            rowNumber++;
        }

        return records;
    }
}
