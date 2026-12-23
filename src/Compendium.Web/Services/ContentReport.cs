using Compendium.Okf;

namespace Compendium.Web.Services;

/// <summary>One concept's use over the period, and what about it may need a curator's attention.</summary>
public sealed record ConceptReport(
    string Id, string Title, string Type, string Status, ConceptUsage Usage, int SavedBy, IReadOnlyList<string> Attention)
{
    /// <summary>Opened, read or retrieved by anyone or anything in the period.</summary>
    public bool Used => Usage.Views + Usage.ApiReads + Usage.AssistantReads > 0;
}

/// <summary>A bundle's usage and content health over some months: signals to review, never verdicts.</summary>
public sealed record ContentReport(
    DateTime From, DateTime To, int Searches, int SearchesWithoutResults,
    IReadOnlyList<(string Query, int Count)> Unanswered, bool KeepsSearchText, IReadOnlyList<ConceptReport> Concepts)
{
    public const int MaxMonths = 12;

    public static ContentReport Build(BundleEntry entry, Bundle bundle, UsageStore usage, BookmarkStore bookmarks, int months, DateTime nowUtc)
    {
        months = Math.Clamp(months, 1, MaxMonths);
        var from = new DateTime(nowUtc.Year, nowUtc.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(1 - months);
        var used = usage.Between(entry, from, nowUtc);
        var saved = bookmarks.PeopleSaving(entry);
        var comments = ConceptComments.Open(entry.Root).GroupBy(t => t.Concept).ToDictionary(g => g.Key, g => g.ToList());
        var now = new DateTimeOffset(nowUtc, TimeSpan.Zero);

        var rows = bundle.Concepts.Values.Select(concept =>
        {
            var attention = new List<string>();
            if (ConceptTrust.IsStale(concept, now))
            {
                attention.Add($"Past its review date ({ConceptTrust.StaleAfter(concept)!.Value:yyyy-MM-dd})");
            }

            if (concept.Status.Equals("draft", StringComparison.OrdinalIgnoreCase))
            {
                attention.Add("Draft, waiting for review");
            }
            else if (concept.Status.Equals("stable", StringComparison.OrdinalIgnoreCase) && ConceptTrust.Tier(concept) == TrustTier.Unverified)
            {
                attention.Add("Stable but nobody has verified it");
            }

            if (comments.GetValueOrDefault(concept.Id) is { } open)
            {
                var corrections = open.Count(t => t.Kind == CommentKind.Correction);
                var summary = $"{open.Count} open comment{(open.Count == 1 ? "" : "s")}";
                attention.Add(corrections == 0 ? summary
                    : $"{summary}, {corrections} suggesting {(corrections == 1 ? "a correction" : "corrections")}");
            }

            if (Links.BrokenLinks(bundle, concept.Id) is { Count: > 0 } broken)
            {
                attention.Add($"Links that lead nowhere: {string.Join(", ", broken)}");
            }

            var counts = used.Concepts.GetValueOrDefault(concept.Id) ?? new ConceptUsage();
            var report = new ConceptReport(concept.Id, concept.Title, concept.Type, concept.Status, counts, saved.GetValueOrDefault(concept.Id), attention);
            if (!report.Used && usage.Enabled)
            {
                attention.Add("Nobody opened it in this period: worth a look, not proof it's out of date");
            }

            return report;
        });

        return new ContentReport(
            from, nowUtc, used.Searches, used.SearchesWithoutResults,
            [.. used.Unanswered.OrderByDescending(u => u.Value).ThenBy(u => u.Key, StringComparer.Ordinal).Take(25).Select(u => (u.Key, u.Value))],
            usage.KeepsSearchText,
            [.. rows.OrderByDescending(r => r.Attention.Count).ThenBy(r => r.Title, StringComparer.OrdinalIgnoreCase)]);
    }
}
