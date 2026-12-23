using System.Text.Json;
using Compendium.Okf;

namespace Compendium.Cli;

public static class SearchCommand
{
    public const string Usage = "Usage: compendium search <words> --bundle <path> [--type <type>] [--limit <n>] [--format text|json]";

    public static Task<int> RunAsync(string[] args)
    {
        var bundlePath = Option(args, "--bundle");
        var type = Option(args, "--type");
        var format = Option(args, "--format") ?? "text";
        var limit = int.TryParse(Option(args, "--limit"), out var n) && n > 0 ? n : 10;
        var query = string.Join(' ', Positional(args));

        if (bundlePath is null || query.Length == 0 || format is not ("text" or "json"))
        {
            Console.WriteLine(Usage);
            return Task.FromResult(1);
        }

        if (!Directory.Exists(bundlePath))
        {
            Console.WriteLine($"Bundle not found: {bundlePath}");
            return Task.FromResult(1);
        }

        var bundle = BundleLoader.LoadBundle(bundlePath);
        var now = DateTimeOffset.UtcNow;
        var hits = ConceptSearch.Search(bundle, query, now, limit,
            c => type is null || string.Equals(c.Type, type, StringComparison.OrdinalIgnoreCase));
        Console.WriteLine(format == "json" ? FormatJson(hits, now) : FormatText(hits, query, now));
        return Task.FromResult(0);
    }

    public static string FormatText(IReadOnlyList<SearchHit> hits, string query, DateTimeOffset now)
    {
        if (hits.Count == 0)
        {
            return $"No concepts matched '{query}'.";
        }

        return string.Join("\n\n", hits.Select((h, i) =>
            $"{i + 1}. {h.Concept.Id}: {h.Concept.Title} [{ConceptTrust.Describe(h.Concept, now)}]\n   {h.Snippet}"));
    }

    public static string FormatJson(IReadOnlyList<SearchHit> hits, DateTimeOffset now) =>
        JsonSerializer.Serialize(hits.Select(h => new
        {
            id = h.Concept.Id,
            title = h.Concept.Title,
            type = h.Concept.Type,
            status = h.Concept.Status,
            trust = ConceptTrust.Label(ConceptTrust.Tier(h.Concept)),
            stale = ConceptTrust.IsStale(h.Concept, now),
            score = h.Score,
            matched = h.MatchedTerms,
            snippet = h.Snippet,
        }), new JsonSerializerOptions { WriteIndented = true });

    private static IEnumerable<string> Positional(string[] args)
    {
        for (var i = 1; i < args.Length; i++)
        {
            if (args[i].StartsWith("--", StringComparison.Ordinal))
            {
                i++;
                continue;
            }

            yield return args[i];
        }
    }

    private static string? Option(string[] args, string name)
    {
        var at = Array.IndexOf(args, name);
        return at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
    }
}
