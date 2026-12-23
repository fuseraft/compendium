using System.Globalization;

namespace Compendium.Okf;

/// <summary>Trust tiers from SPEC.md §5.3, lowest to highest.</summary>
public enum TrustTier
{
    Unverified,
    MachineConfirmed,
    HumanReviewed,
}

/// <summary>Reads a concept's trust and lifecycle signals (SPEC.md §5.2–§5.5).</summary>
public static class ConceptTrust
{
    public static TrustTier Tier(Concept concept)
    {
        var verifiers = Verifications(concept).Select(v => v.By).ToList();
        if (verifiers.Count == 0)
        {
            return TrustTier.Unverified;
        }

        return verifiers.Any(by => by.StartsWith("human:", StringComparison.Ordinal))
            ? TrustTier.HumanReviewed
            : TrustTier.MachineConfirmed;
    }

    /// <summary>Each verification event; a bare mapping counts as a one-element list.</summary>
    public static IReadOnlyList<(string By, DateTimeOffset? At)> Verifications(Concept concept)
    {
        if (!concept.Frontmatter.TryGetValue("verified", out var value) || value is null)
        {
            return [];
        }

        var entries = value is IDictionary<object, object> single ? [single] : value is IEnumerable<object> list
            ? list.OfType<IDictionary<object, object>>().ToList()
            : [];

        return entries
            .Select(e => (By: Text(e, "by"), At: Instant(e.TryGetValue("at", out var at) ? at : null)))
            .Where(e => e.By.Length > 0)
            .ToList();
    }

    public static DateTimeOffset? StaleAfter(Concept concept) =>
        concept.Frontmatter.TryGetValue("stale_after", out var value) ? Instant(value) : null;

    public static bool IsStale(Concept concept, DateTimeOffset now) =>
        StaleAfter(concept) is { } staleAfter && now >= staleAfter;

    /// <summary>A short label for people and agents, such as "stable, human-reviewed" or "draft, unverified, stale".</summary>
    public static string Describe(Concept concept, DateTimeOffset now)
    {
        var parts = new List<string> { concept.Status, Label(Tier(concept)) };
        if (IsStale(concept, now))
        {
            parts.Add($"stale since {StaleAfter(concept):yyyy-MM-dd}");
        }

        return string.Join(", ", parts);
    }

    public static string Label(TrustTier tier) => tier switch
    {
        TrustTier.HumanReviewed => "human-reviewed",
        TrustTier.MachineConfirmed => "machine-confirmed",
        _ => "unverified",
    };

    private static string Text(IDictionary<object, object> entry, string key) =>
        entry.TryGetValue(key, out var value) ? value?.ToString()?.Trim() ?? "" : "";

    private static DateTimeOffset? Instant(object? value) =>
        value?.ToString() is { } text &&
        DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var instant)
            ? instant
            : null;
}
