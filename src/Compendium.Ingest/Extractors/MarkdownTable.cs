using System.Text;

namespace Compendium.Ingest.Extractors;

// A table from a document as a markdown table, its first row the header, so it renders as one.
internal static class MarkdownTable
{
    public static string From(IReadOnlyList<IReadOnlyList<string>> rows)
    {
        var width = rows.Count == 0 ? 0 : rows.Max(r => r.Count);
        if (width == 0)
        {
            return "";
        }

        var sb = new StringBuilder();
        for (var i = 0; i < rows.Count; i++)
        {
            var cells = Enumerable.Range(0, width).Select(c => c < rows[i].Count ? Cell(rows[i][c]) : "");
            sb.Append("| ").Append(string.Join(" | ", cells)).Append(" |\n");
            if (i == 0)
            {
                sb.Append('|').Append(string.Concat(Enumerable.Repeat(" --- |", width))).Append('\n');
            }
        }

        return sb.ToString().TrimEnd('\n');
    }

    private static string Cell(string text) =>
        string.Join(' ', text.Split((char[])['\r', '\n', '\t', ' '], StringSplitOptions.RemoveEmptyEntries)).Replace("|", "\\|");
}
