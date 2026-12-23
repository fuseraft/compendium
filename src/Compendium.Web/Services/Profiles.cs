using Compendium.Okf;

namespace Compendium.Web.Services;

/// <summary>Recognition for work that helps others: never for how much someone approved.</summary>
public sealed record Recognition(string Name, string Why);

/// <summary>What one person has done in a bundle, read from the bundle's own records.</summary>
public sealed record ContributionProfile(
    string Actor,
    IReadOnlyList<Concept> Wrote,
    IReadOnlyList<Concept> Verified,
    int Comments,
    int CorrectionsAccepted,
    int ItemsAccepted,
    int ReviewsWithReasons,
    IReadOnlyList<Recognition> Recognitions)
{
    public const int ReliedOnCitations = 5;
    public const int ReliedOnSavers = 3;
    public const int ConstructiveReviews = 3;

    public bool IsEmpty => Wrote.Count + Verified.Count + Comments + ItemsAccepted + ReviewsWithReasons == 0;

    /// <summary>Recognition is optional: Compendium:Recognition:Enabled turns it on.</summary>
    public static ContributionProfile Build(
        BundleEntry entry, Bundle bundle, string actor, UsageStore usage, BookmarkStore bookmarks, bool recognize, DateTime nowUtc)
    {
        var wrote = bundle.Concepts.Values.Where(c => BundleService.GeneratedBy(c) == actor).OrderBy(c => c.Title, StringComparer.OrdinalIgnoreCase).ToList();
        var verified = bundle.Concepts.Values
            .Where(c => BundleService.GeneratedBy(c) != actor && ConceptTrust.Verifications(c).Any(v => v.By == actor))
            .OrderBy(c => c.Title, StringComparer.OrdinalIgnoreCase).ToList();

        var threads = AllThreads(entry.Root, bundle).ToList();
        var comments = threads.Count(t => t.By == actor) + threads.Sum(t => t.Replies.Count(r => r.By == actor));
        var corrections = threads.Count(t => t.By == actor && t.Kind == CommentKind.Correction && t.State == Compendium.Okf.ThreadState.Accepted);

        var submissions = Submissions.All(entry.Root);
        var itemsAccepted = submissions.Where(s => s.By == actor)
            .Sum(s => s.Items.Count(i => i.Decision?.Outcome is ItemOutcome.NewConcept or ItemOutcome.UpdateConcept or ItemOutcome.Link or ItemOutcome.Record));
        // Turning something down or asking for changes always comes with a reason, so these are explained reviews.
        var reasoned = submissions.SelectMany(s => s.Items).Count(i =>
            i.Decision is { Outcome: ItemOutcome.Rejected or ItemOutcome.ChangesRequested } d && d.By == actor);

        var recognitions = new List<Recognition>();
        if (recognize)
        {
            var year = new DateTime(nowUtc.Year, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            var used = usage.Between(entry, year, nowUtc);
            var saved = bookmarks.PeopleSaving(entry);
            var reliedOn = wrote.Where(c => c.Status.Equals("stable", StringComparison.OrdinalIgnoreCase)
                && ((used.Concepts.GetValueOrDefault(c.Id)?.AssistantCited ?? 0) >= ReliedOnCitations || saved.GetValueOrDefault(c.Id) >= ReliedOnSavers)).ToList();

            if (reliedOn.Count > 0)
            {
                recognitions.Add(new Recognition("Relied on",
                    $"{Plural(reliedOn.Count, "concept")} they wrote {(reliedOn.Count == 1 ? "is" : "are")} cited or bookmarked often this year."));
            }

            if (corrections > 0)
            {
                recognitions.Add(new Recognition("Sharp eye", $"{Plural(corrections, "correction")} they suggested {(corrections == 1 ? "was" : "were")} accepted."));
            }

            if (itemsAccepted > 0)
            {
                recognitions.Add(new Recognition("Shares what they know", $"{Plural(itemsAccepted, "item")} they submitted {(itemsAccepted == 1 ? "was" : "were")} accepted."));
            }

            if (reasoned >= ConstructiveReviews)
            {
                recognitions.Add(new Recognition("Constructive reviewer", $"Explained why in {reasoned} reviews that asked for changes or turned something down."));
            }
        }

        return new ContributionProfile(actor, wrote, verified, comments, corrections, itemsAccepted, reasoned, recognitions);
    }

    private static IEnumerable<CommentThread> AllThreads(string root, Bundle bundle) =>
        bundle.Concepts.Keys.SelectMany(id => ConceptComments.For(root, id));

    private static string Plural(int count, string noun) => $"{count} {noun}{(count == 1 ? "" : "s")}";
}
