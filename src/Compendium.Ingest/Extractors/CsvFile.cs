using System.Globalization;
using CsvHelper;

namespace Compendium.Ingest.Extractors;

// The one place CSV files are opened, so every extractor parses them the same way.
internal static class CsvFile
{
    // Comma only: CsvHelper otherwise guesses the separator, and a guess could split a comma file
    // on a semicolon in its header. A stray quote (5" pipe) is kept as text, but a quote that's
    // never closed fails the file: recovering would fold every later row into one field.
    private static readonly CsvReaderOptions Options = CsvReaderOptions.Default with
    {
        TrackLineNumbers = true,
        Separator = ',',
        DetectSeparatorHint = false,
        FormatProvider = CultureInfo.InvariantCulture,
        OnMalformedRecord = record =>
        {
            if (record.Reason == CsvMalformedReason.UnterminatedQuote)
            {
                throw new InvalidDataException(
                    $"Malformed CSV on line {record.LineNumber}: a quoted field is never closed.");
            }
        },
    };

    /// <summary>Opens a CSV file with its header row read.</summary>
    public static CsvReader Open(string filePath)
    {
        var csv = CsvReader.Create(new StreamReader(filePath), Options, leaveOpen: false);
        try
        {
            csv.ReadHeader();
            if (csv.Headers.Count == 0)
            {
                throw new InvalidDataException("No header record was found.");
            }
        }
        catch
        {
            csv.Dispose();
            throw;
        }

        return csv;
    }
}
