using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Compendium.Ingest.Extractors;

// Turns an HTML page into readable text: its title, headings, paragraphs, lists, tables and code. Ported from fuseraft-cli.
internal static class HtmlText
{
    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.NonBacktracking | RegexOptions.CultureInvariant;

    private static readonly Regex Comments = new(@"<!--.*?-->", Options);
    private static readonly Regex Invisible = new(
        @"<(script|style|noscript|template|svg|iframe|canvas)\b[^>]*>.*?</(script|style|noscript|template|svg|iframe|canvas)\s*>", Options);
    private static readonly Regex Chrome = new(@"<(nav|footer)\b[^>]*>.*?</(nav|footer)\s*>", Options);
    private static readonly Regex Title = new(@"<title\b[^>]*>(?<t>.*?)</title\s*>", Options);
    // Opening and closing tags only: with NonBacktracking, a trailing (?<b>.*) capture comes back empty when the
    // page ends in a newline (.NET 10.0.15), so the content between them is cut out by position instead.
    private static readonly Regex MainOpen = new(@"<main\b[^>]*>", Options);
    private static readonly Regex MainClose = new(@"</main\s*>", Options);
    private static readonly Regex ArticleOpen = new(@"<article\b[^>]*>", Options);
    private static readonly Regex ArticleClose = new(@"</article\s*>", Options);
    private static readonly Regex BodyOpen = new(@"<body\b[^>]*>", Options);
    private static readonly Regex Pre = new(@"<pre\b[^>]*>(?<b>.*?)</pre\s*>", Options);
    private static readonly Regex Heading = new(@"<h(?<n>[1-6])\b[^>]*>", Options);
    private static readonly Regex ListItem = new(@"<li\b[^>]*>", Options);
    private static readonly Regex Break = new(@"<br\b[^>]*>", Options);
    // <li> starts its own line (ListItem), so </li> adds none: one item per line, without blank lines between.
    private static readonly Regex Block = new(
        @"</?(p|div|section|article|header|aside|main|ul|ol|dl|dt|dd|table|thead|tbody|blockquote|figure|figcaption|form|h[1-6]|hr|details|summary)\b[^>]*>", Options);
    private static readonly Regex Tag = new(@"<[^>]*>", Options);
    private static readonly Regex Spaces = new(@"[ \t\f\v\r\u00A0]+", RegexOptions.NonBacktracking);
    private static readonly Regex SourceWhitespace = new(@"\s+", RegexOptions.NonBacktracking);
    private static readonly Regex Placeholder = new(@"\u0001\d+\u0001", RegexOptions.NonBacktracking);
    private static readonly Regex Table = new(@"<table\b[^>]*>(?<b>.*?)</table\s*>", Options);
    private static readonly Regex TableRow = new(@"<tr\b[^>]*>", Options);
    private static readonly Regex TableCell = new(@"<t[dh]\b[^>]*>", Options);
    private static readonly Regex TablePlaceholder = new(@"\u0002\d+\u0002", RegexOptions.NonBacktracking);
    private static readonly Regex BlankLines = new(@"\n{3,}", RegexOptions.NonBacktracking);

    /// <summary>The page's title (empty when it has none) and its readable text.</summary>
    public static (string Title, string Text) Convert(string html)
    {
        html = Comments.Replace(html, string.Empty);
        html = Invisible.Replace(html, string.Empty);

        var title = Title.Match(html) is { Success: true } t ? Inline(t.Groups["t"].Value) : string.Empty;

        // The page's own content, without the site's menus, when it marks it out.
        var content = Between(html, MainOpen, MainClose)
                    ?? Between(html, ArticleOpen, ArticleClose)
                    ?? Between(html, BodyOpen, null)
                    ?? html;
        content = Chrome.Replace(content, string.Empty);

        // Code keeps its line breaks and indentation, so it's set aside before whitespace is collapsed.
        var blocks = new List<string>();
        content = Pre.Replace(content, match =>
        {
            blocks.Add(WebUtility.HtmlDecode(Tag.Replace(Break.Replace(match.Groups["b"].Value, "\n"), string.Empty)).Trim('\n'));
            return $"\u0001{blocks.Count - 1}\u0001";
        });

        // Tables become markdown tables, set aside like code so their rows survive.
        var tables = new List<string>();
        content = Table.Replace(content, match =>
        {
            var rows = TableRow.Split(match.Groups["b"].Value).Skip(1)
                .Select(row => (IReadOnlyList<string>)TableCell.Split(row).Skip(1).Select(Inline).ToList())
                .Where(cells => cells.Count > 0)
                .ToList();
            tables.Add(MarkdownTable.From(rows));
            return $"\u0002{tables.Count - 1}\u0002";
        });

        // Outside <pre>, a line break in the source is only a space: the page's own breaks come from its tags.
        content = SourceWhitespace.Replace(content, " ");
        content = Placeholder.Replace(content, "\n$0\n");
        content = TablePlaceholder.Replace(content, "\n\n$0\n\n");

        content = Heading.Replace(content, h => "\n\n" + new string('#', h.Groups["n"].Value[0] - '0') + " ");
        content = ListItem.Replace(content, "\n- ");
        content = Break.Replace(content, "\n");
        content = Block.Replace(content, "\n");
        content = WebUtility.HtmlDecode(Tag.Replace(content, string.Empty));

        var sb = new StringBuilder();
        foreach (var raw in content.Split('\n'))
        {
            var line = Spaces.Replace(raw, " ").Trim();
            if (line.Length > 2 && line[0] == '\u0001' && line[^1] == '\u0001'
                && int.TryParse(line.AsSpan(1, line.Length - 2), out var i) && i < blocks.Count)
                sb.Append("```\n").Append(blocks[i]).Append("\n```\n");
            else if (line.Length > 2 && line[0] == '\u0002' && line[^1] == '\u0002'
                && int.TryParse(line.AsSpan(1, line.Length - 2), out var ti) && ti < tables.Count)
                sb.Append(tables[ti]).Append('\n');
            else
                sb.Append(line).Append('\n');
        }

        var text = BlankLines.Replace(sb.ToString(), "\n\n").Trim();
        return (title, text);
    }

    // From the end of the first opening tag to the start of the last closing tag after it, or to the end without one.
    private static string? Between(string html, Regex open, Regex? close)
    {
        var start = open.Match(html);
        if (!start.Success)
        {
            return null;
        }

        var from = start.Index + start.Length;
        if (close is null)
        {
            return html[from..];
        }

        var end = close.Matches(html, from).LastOrDefault();
        return end is null ? null : html[from..end.Index];
    }

    private static string Inline(string html) =>
        Spaces.Replace(WebUtility.HtmlDecode(Tag.Replace(html, string.Empty)).Replace('\n', ' '), " ").Trim();
}
