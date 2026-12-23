using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace Compendium.Okf;

public sealed record SearchHit(Concept Concept, double Score, IReadOnlyList<string> MatchedTerms, string Snippet);

/// <summary>
/// Ranked keyword search over the fields OKF defines: title, tags, type, description, id and body.
/// Words, not vectors: a person can see why each result matched, and trust signals move results up or down.
/// </summary>
public static partial class ConceptSearch
{
    private const double Title = 6, Tags = 4, Id = 3, Description = 3, Type = 2, Body = 1;

    private static readonly HashSet<string> StopWords = new(StringComparer.Ordinal)
    {
        "a", "an", "and", "are", "as", "at", "be", "by", "can", "do", "does", "for", "from", "has", "have", "how",
        "i", "in", "is", "it", "its", "me", "my", "of", "on", "or", "our", "that", "the", "their", "this", "to",
        "was", "we", "what", "when", "where", "which", "who", "why", "with", "you", "about", "tell", "show",
    };

    private static readonly ConditionalWeakTable<Bundle, Dictionary<string, Fields>> Cache = new();

    public static IReadOnlyList<SearchHit> Search(
        Bundle bundle, string query, DateTimeOffset now, int limit = 10, Func<Concept, bool>? filter = null)
    {
        var terms = Terms(query);
        if (terms.Count == 0)
        {
            return [];
        }

        var phrase = string.Join(' ', Words(query));
        var fields = Cache.GetValue(bundle, b => b.Concepts.ToDictionary(kv => kv.Key, kv => new Fields(kv.Value)));

        return bundle.Concepts.Values
            .Where(c => filter is null || filter(c))
            .Select(c => Score(c, fields[c.Id], terms, phrase, now))
            .OfType<SearchHit>()
            .OrderByDescending(h => h.Score)
            .ThenBy(h => h.Concept.Id, StringComparer.Ordinal)
            .Take(Math.Max(1, limit))
            .ToList();
    }

    /// <summary>The words of a query that carry meaning: lowercased, without common words unless that's all there is.</summary>
    public static IReadOnlyList<string> Terms(string query)
    {
        var words = Words(query).Distinct().ToList();
        var meaningful = words.Where(w => !StopWords.Contains(w)).ToList();
        return meaningful.Count > 0 ? meaningful : words;
    }

    private static SearchHit? Score(Concept concept, Fields f, IReadOnlyList<string> terms, string phrase, DateTimeOffset now)
    {
        double total = 0;
        var matched = new List<string>();
        foreach (var term in terms)
        {
            var best = Math.Max(
                Math.Max(Title * Match(f.Title, term), Tags * Match(f.Tags, term)),
                Math.Max(
                    Math.Max(Id * Match(f.Id, term), Description * Match(f.Description, term)),
                    Type * Match(f.Type, term)));
            var body = Body * BodyMatch(f, term);
            var score = Math.Max(best, body) + (best > 0 ? body * 0.5 : 0);
            if (score > 0)
            {
                matched.Add(term);
                total += score;
            }
        }

        if (matched.Count == 0)
        {
            return null;
        }

        if (terms.Count > 1)
        {
            if (concept.Title.Contains(phrase, StringComparison.OrdinalIgnoreCase)) total += Title;
            else if (concept.Description.Contains(phrase, StringComparison.OrdinalIgnoreCase)) total += Description;
            else if (f.BodyText.Contains(phrase, StringComparison.Ordinal)) total += Body * 2;
        }

        var coverage = (double)matched.Count / terms.Count;
        total *= coverage * coverage * Trust(concept, now);
        return new SearchHit(concept, Math.Round(total, 3), matched, Snippet(concept, matched));
    }

    // Trust is advisory (SPEC.md §5.3): it reorders results, never hides them.
    private static double Trust(Concept concept, DateTimeOffset now)
    {
        var weight = concept.Status.ToLowerInvariant() switch
        {
            "deprecated" => 0.5,
            "draft" => 0.85,
            _ => 1.0,
        };
        weight *= ConceptTrust.Tier(concept) switch
        {
            TrustTier.HumanReviewed => 1.15,
            TrustTier.MachineConfirmed => 1.05,
            _ => 1.0,
        };
        return ConceptTrust.IsStale(concept, now) ? weight * 0.7 : weight;
    }

    // Exact word: 1. One word starting with the other (invoice / invoices / invoicing): 0.7.
    private static double Match(IReadOnlySet<string> words, string term)
    {
        if (words.Contains(term))
        {
            return 1;
        }

        return term.Length >= 4 && words.Any(w => w.Length >= 4 && (w.StartsWith(term, StringComparison.Ordinal) || term.StartsWith(w, StringComparison.Ordinal)))
            ? 0.7
            : 0;
    }

    private static double BodyMatch(Fields f, string term)
    {
        var quality = Match(f.BodyWords, term);
        if (quality == 0)
        {
            return 0;
        }

        var count = f.BodyCounts.TryGetValue(term, out var n) ? n : 1;
        return quality * (1 + 0.25 * Math.Min(count - 1, 4));
    }

    private static string Snippet(Concept concept, IReadOnlyList<string> matched)
    {
        foreach (var line in Paragraphs(concept.Body))
        {

            var at = matched.Select(t => line.IndexOf(t, StringComparison.OrdinalIgnoreCase)).Where(i => i >= 0).DefaultIfEmpty(-1).Min();
            if (at < 0)
            {
                continue;
            }

            var start = Math.Max(0, at - 60);
            var length = Math.Min(line.Length - start, 180);
            return (start > 0 ? "…" : "") + line.Substring(start, length) + (start + length < line.Length ? "…" : "");
        }

        return concept.Description;
    }

    // Markdown wraps prose across lines; a snippet reads better from the whole paragraph or list item.
    private static IEnumerable<string> Paragraphs(string body)
    {
        var current = new List<string>();
        foreach (var raw in body.Replace("\r", "").Split('\n').Append(""))
        {
            var line = raw.Trim();
            var startsItem = ListItem().IsMatch(line);
            if (line.Length == 0 || line.StartsWith('#') || startsItem)
            {
                if (current.Count > 0)
                {
                    yield return MarkdownLink().Replace(string.Join(' ', current), "$1");
                    current.Clear();
                }

                if (line.Length == 0 || line.StartsWith('#'))
                {
                    continue;
                }
            }

            current.Add(line);
        }
    }

    private static IEnumerable<string> Words(string text) =>
        WordPattern().Matches(text).Select(m => m.Value.ToLowerInvariant());

    private sealed class Fields
    {
        public Fields(Concept c)
        {
            Title = Words(c.Title).ToHashSet();
            Tags = c.Tags.SelectMany(Words).ToHashSet();
            Id = Words(c.Id).ToHashSet();
            Description = Words(c.Description).ToHashSet();
            Type = Words(c.Type).ToHashSet();
            var body = Words(c.Body).ToList();
            BodyWords = body.ToHashSet();
            BodyCounts = body.GroupBy(w => w).ToDictionary(g => g.Key, g => g.Count());
            BodyText = string.Join(' ', body);
        }

        public HashSet<string> Title { get; }
        public HashSet<string> Tags { get; }
        public HashSet<string> Id { get; }
        public HashSet<string> Description { get; }
        public HashSet<string> Type { get; }
        public HashSet<string> BodyWords { get; }
        public Dictionary<string, int> BodyCounts { get; }
        public string BodyText { get; }
    }

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex WordPattern();

    [GeneratedRegex(@"^([*+-]|\d+[.)])\s")]
    private static partial Regex ListItem();

    [GeneratedRegex(@"\[([^\]]*)\]\([^)]*\)")]
    private static partial Regex MarkdownLink();
}
