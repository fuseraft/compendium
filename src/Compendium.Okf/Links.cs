using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace Compendium.Okf;

// Resolves markdown links between concepts per SPEC.md §6. Broken and
// external links are tolerated, not errors (SPEC.md §11).
public static partial class Links
{
    [GeneratedRegex(@"\[[^\]]*\]\(([^)]+)\)", RegexOptions.Compiled)]
    private static partial Regex LinkPattern();

    public static string? ResolveLink(Bundle bundle, string fromConceptId, string href)
    {
        if (href.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            href.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
            href.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var path = href.Split('#')[0].Trim();
        if (path.Length == 0)
        {
            return null;
        }

        string candidate;
        if (path.StartsWith('/'))
        {
            candidate = path[1..];
        }
        else
        {
            var fromDir = fromConceptId.Contains('/')
                ? fromConceptId[..fromConceptId.LastIndexOf('/')]
                : string.Empty;
            candidate = Normalize(fromDir, path);
        }

        if (candidate.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
        {
            candidate = candidate[..^".md".Length];
        }

        return bundle.Concepts.ContainsKey(candidate) ? candidate : null;
    }

    public static IReadOnlyList<string> OutgoingLinks(Bundle bundle, string conceptId)
    {
        if (!bundle.Concepts.TryGetValue(conceptId, out var concept))
        {
            return [];
        }

        var seen = new HashSet<string>();
        var result = new List<string>();

        foreach (Match match in LinkPattern().Matches(concept.Body))
        {
            var target = ResolveLink(bundle, conceptId, match.Groups[1].Value.Trim());
            if (target is not null && seen.Add(target))
            {
                result.Add(target);
            }
        }

        return result;
    }

    /// <summary>Links to another concept's file that don't lead to one: tolerated by OKF, but worth a curator's look.</summary>
    public static IReadOnlyList<string> BrokenLinks(Bundle bundle, string conceptId)
    {
        if (!bundle.Concepts.TryGetValue(conceptId, out var concept))
        {
            return [];
        }

        return [.. LinkPattern().Matches(concept.Body)
            .Select(m => m.Groups[1].Value.Trim())
            .Where(href => !href.Contains("://", StringComparison.Ordinal) && !href.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)
                && href.Split('#')[0].EndsWith(".md", StringComparison.OrdinalIgnoreCase)
                && ResolveLink(bundle, conceptId, href) is null)
            .Distinct(StringComparer.Ordinal)];
    }

    private static readonly ConditionalWeakTable<Bundle, Dictionary<string, List<string>>> IncomingCache = new();

    /// <summary>The concepts that link to this one, so a reader can follow links in both directions.</summary>
    public static IReadOnlyList<string> Backlinks(Bundle bundle, string conceptId)
    {
        var incoming = IncomingCache.GetValue(bundle, b =>
        {
            var map = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (var from in b.Concepts.Keys.Order(StringComparer.Ordinal))
            {
                foreach (var to in OutgoingLinks(b, from).Where(to => to != from))
                {
                    (map.TryGetValue(to, out var list) ? list : map[to] = []).Add(from);
                }
            }

            return map;
        });

        return incoming.TryGetValue(conceptId, out var sources) ? sources : [];
    }

    internal static string Normalize(string baseDir, string relativePath)
    {
        var segments = new List<string>(baseDir.Length == 0 ? [] : baseDir.Split('/'));

        foreach (var segment in relativePath.Split('/'))
        {
            switch (segment)
            {
                case "" or ".":
                    continue;
                case "..":
                    if (segments.Count > 0)
                    {
                        segments.RemoveAt(segments.Count - 1);
                    }

                    continue;
                default:
                    segments.Add(segment);
                    break;
            }
        }

        return string.Join('/', segments);
    }
}
