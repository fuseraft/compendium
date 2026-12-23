using System.Text.Json;
using System.Text.Json.Serialization;

namespace Compendium.Okf;

public enum SubmissionState
{
    /// <summary>Some items wait for a reviewer.</summary>
    Open,

    /// <summary>Nothing waits for a reviewer, and the submitter was asked to change something.</summary>
    ChangesRequested,

    /// <summary>Every item is decided.</summary>
    Closed,

    Withdrawn,
}

/// <summary>What a reviewer did with one item.</summary>
public enum ItemOutcome
{
    /// <summary>Made a new concept of it.</summary>
    NewConcept,

    /// <summary>Changed an existing concept's body with it.</summary>
    UpdateConcept,

    /// <summary>Linked one concept to another.</summary>
    Link,

    /// <summary>Kept it on record in the submission, without changing any concept.</summary>
    Record,

    Rejected,
    ChangesRequested,
}

public sealed record ItemDecision(ItemOutcome Outcome, string By, DateTimeOffset At, string? Reason, string? Concept);

/// <summary>One piece of a submission: written text, one record from an uploaded file, or a filled-in form.</summary>
public sealed record SubmissionItem
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public required string Content { get; init; }

    /// <summary>The uploaded file the item came from.</summary>
    public string? Source { get; init; }

    /// <summary>The form's answers, when the item came from a form.</summary>
    public IReadOnlyDictionary<string, string>? Fields { get; init; }

    public ItemDecision? Decision { get; init; }

    public bool IsWaiting => Decision is null;
}

public sealed record SubmissionMessage(string By, DateTimeOffset At, string Text);

/// <summary>What a contributor offered the bundle, waiting for a reviewer to decide on each part of it.</summary>
public sealed record Submission
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public required string By { get; init; }
    public required DateTimeOffset At { get; init; }
    public string? Note { get; init; }

    /// <summary>The form it was made with, if any.</summary>
    public string? Form { get; init; }

    public required IReadOnlyList<SubmissionItem> Items { get; init; }
    public IReadOnlyList<SubmissionMessage> Messages { get; init; } = [];
    public bool Withdrawn { get; init; }

    [JsonIgnore]
    public SubmissionState State =>
        Withdrawn ? SubmissionState.Withdrawn
        : Items.Any(i => i.IsWaiting) ? SubmissionState.Open
        : Items.Any(i => i.Decision!.Outcome == ItemOutcome.ChangesRequested) ? SubmissionState.ChangesRequested
        : SubmissionState.Closed;
}

/// <summary>The text of a new item.</summary>
public sealed record NewItem(string Title, string Content, string? Source = null, IReadOnlyDictionary<string, string>? Fields = null);

/// <summary>A reviewer's decision on one item, with what each outcome needs.</summary>
public sealed record DecisionRequest(ItemOutcome Outcome, string? Reason = null)
{
    // NewConcept
    public string? Type { get; init; }
    public string? Title { get; init; }
    public string? Description { get; init; }

    // NewConcept and UpdateConcept: the body as the reviewer settled it.
    public string? Body { get; init; }

    // UpdateConcept, and the concept a Link starts from.
    public string? Concept { get; init; }

    // Link
    public string? LinkTo { get; init; }
    public string? LinkText { get; init; }
    public string? Section { get; init; }
}

public sealed record SubmissionResult(bool Success, string Message, Submission? Submission = null);

/// <summary>
/// Submissions, kept in .compendium/submissions/&lt;id&gt;.json. Nothing in one reaches the bundle until a
/// reviewer decides on it, item by item. An accepted item is written as its submitter's work and approved by
/// the reviewer; a concept that was a draft before stays one, so nothing unreviewed is approved with it.
/// </summary>
public static class Submissions
{
    public const int MaxItems = 200;
    public const int MaxContentLength = 200_000;

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.KebabCaseLower) },
    };

    /// <summary>Every submission in the bundle, newest first.</summary>
    public static IReadOnlyList<Submission> All(string bundleRoot)
    {
        var folder = Folder(bundleRoot);
        return Directory.Exists(folder)
            ? [.. Directory.EnumerateFiles(folder, "s-*.json").Select(Read).OfType<Submission>().OrderByDescending(s => s.At)]
            : [];
    }

    public static Submission? Find(string bundleRoot, string id) =>
        IsId(id) && File.Exists(PathOf(bundleRoot, id)) ? Read(PathOf(bundleRoot, id)) : null;

    public static SubmissionResult Submit(
        string bundleRoot, string title, string? note, IReadOnlyList<NewItem> items, string? form, string actor, DateTime atUtc)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return new SubmissionResult(false, "Give the submission a title.");
        }

        if (items.Count == 0 || items.Count > MaxItems)
        {
            return new SubmissionResult(false, items.Count == 0 ? "Add something to submit." : $"Submit at most {MaxItems} items at a time.");
        }

        if (items.FirstOrDefault(i => string.IsNullOrWhiteSpace(i.Title) || string.IsNullOrWhiteSpace(i.Content)) is { } empty)
        {
            return new SubmissionResult(false, $"Every item needs a title and some text{(string.IsNullOrWhiteSpace(empty.Title) ? "" : $" ('{empty.Title}' has none)")}.");
        }

        if (items.Any(i => i.Content.Length > MaxContentLength) || title.Length > 300 || note?.Length > 10_000)
        {
            return new SubmissionResult(false, $"An item's text must be under {MaxContentLength:N0} characters, and the title and note short.");
        }

        var submission = new Submission
        {
            Id = "s-" + Guid.NewGuid().ToString("N")[..12],
            Title = title.Trim(),
            By = actor,
            At = new DateTimeOffset(atUtc, TimeSpan.Zero),
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
            Form = form,
            Items = [.. items.Select((item, n) => new SubmissionItem
            {
                Id = $"i{n + 1}",
                Title = item.Title.Trim(),
                Content = item.Content.Trim(),
                Source = item.Source,
                Fields = item.Fields,
            })],
        };

        return Save(bundleRoot, submission, actor, atUtc, "submit", $"Submit {submission.Id}: {submission.Title}", null);
    }

    /// <summary>Applies a reviewer's decision on one item. The caller checks that the reviewer may.</summary>
    public static SubmissionResult Decide(string bundleRoot, string id, string itemId, DecisionRequest request, string reviewer, DateTime atUtc) =>
        BundleHistory.Exclusive(bundleRoot, () =>
        {
            if (Find(bundleRoot, id) is not { } submission)
            {
                return new SubmissionResult(false, $"No submission '{id}'.");
            }

            if (submission.Withdrawn)
            {
                return new SubmissionResult(false, "The submitter withdrew this submission.");
            }

            if (submission.Items.FirstOrDefault(i => i.Id == itemId) is not { } item)
            {
                return new SubmissionResult(false, $"No item '{itemId}' in '{id}'.");
            }

            if (!item.IsWaiting)
            {
                return new SubmissionResult(false, "That item is already decided.");
            }

            var needsReason = request.Outcome is ItemOutcome.Rejected or ItemOutcome.ChangesRequested;
            if (needsReason && string.IsNullOrWhiteSpace(request.Reason))
            {
                return new SubmissionResult(false, "Say why, so the submitter knows what to do.");
            }

            var applied = Apply(bundleRoot, submission, item, request, reviewer, atUtc);
            if (!applied.Success)
            {
                return new SubmissionResult(false, applied.Message);
            }

            var decision = new ItemDecision(request.Outcome, reviewer, new DateTimeOffset(atUtc, TimeSpan.Zero), Clean(request.Reason), applied.ConceptId);
            var updated = submission with { Items = [.. submission.Items.Select(i => i.Id == itemId ? i with { Decision = decision } : i)] };
            var summary = $"{OutcomeVerb(request.Outcome)} item {itemId} of {id}" + (applied.ConceptId is { } concept ? $" ({concept})" : "");
            return Save(bundleRoot, updated, reviewer, atUtc, "decide", summary, Clean(request.Reason), applied.ConceptId);
        });

    /// <summary>The submitter's new version of an item a reviewer asked them to change; it waits for review again.</summary>
    public static SubmissionResult Revise(string bundleRoot, string id, string itemId, string title, string content, string actor, DateTime atUtc) =>
        BundleHistory.Exclusive(bundleRoot, () =>
        {
            if (Find(bundleRoot, id) is not { } submission || submission.Withdrawn)
            {
                return new SubmissionResult(false, $"No open submission '{id}'.");
            }

            if (submission.By != actor)
            {
                return new SubmissionResult(false, "Only the submitter can revise it.");
            }

            if (submission.Items.FirstOrDefault(i => i.Id == itemId) is not { Decision.Outcome: ItemOutcome.ChangesRequested } item)
            {
                return new SubmissionResult(false, "Only an item a reviewer asked to change can be revised.");
            }

            if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(content) || content.Length > MaxContentLength)
            {
                return new SubmissionResult(false, "The item needs a title and some text.");
            }

            var note = new SubmissionMessage(actor, new DateTimeOffset(atUtc, TimeSpan.Zero),
                $"Revised {itemId} after: {item.Decision!.Reason}");
            var updated = submission with
            {
                Items = [.. submission.Items.Select(i => i.Id == itemId ? i with { Title = title.Trim(), Content = content.Trim(), Decision = null } : i)],
                Messages = [.. submission.Messages, note],
            };
            return Save(bundleRoot, updated, actor, atUtc, "revise", $"Revise item {itemId} of {id}", null);
        });

    public static SubmissionResult Withdraw(string bundleRoot, string id, string actor, DateTime atUtc) =>
        BundleHistory.Exclusive(bundleRoot, () =>
            Find(bundleRoot, id) is not { } submission ? new SubmissionResult(false, $"No submission '{id}'.")
            : submission.By != actor ? new SubmissionResult(false, "Only the submitter can withdraw it.")
            : submission.State is not (SubmissionState.Open or SubmissionState.ChangesRequested) ? new SubmissionResult(false, "It's already closed.")
            : Save(bundleRoot, submission with { Withdrawn = true }, actor, atUtc, "withdraw", $"Withdraw {id}", null));

    public static SubmissionResult Message(string bundleRoot, string id, string text, string actor, DateTime atUtc)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 10_000)
        {
            return new SubmissionResult(false, "Write a message under 10,000 characters.");
        }

        return BundleHistory.Exclusive(bundleRoot, () =>
            Find(bundleRoot, id) is not { } submission
                ? new SubmissionResult(false, $"No submission '{id}'.")
                : Save(bundleRoot, submission with { Messages = [.. submission.Messages, new SubmissionMessage(actor, new DateTimeOffset(atUtc, TimeSpan.Zero), text.Trim())] },
                    actor, atUtc, "message", $"Message on {id}", null));
    }

    /// <summary>Concepts like the item, from the bundle's own search: possible duplicates and where it could belong. Never applied by themselves.</summary>
    public static IReadOnlyList<SearchHit> Similar(Bundle bundle, SubmissionItem item, DateTimeOffset now, int limit = 5)
    {
        var words = item.Title + " " + string.Join(' ', item.Content.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Take(60));
        return ConceptSearch.Search(bundle, words, now, limit);
    }

    /// <summary>The type the most similar concepts share, as a suggestion for a new concept.</summary>
    public static string? SuggestedType(IReadOnlyList<SearchHit> similar) =>
        similar.GroupBy(h => h.Concept.Type).OrderByDescending(g => g.Sum(h => h.Score)).Select(g => g.Key).FirstOrDefault();

    private static WriteResult Apply(string bundleRoot, Submission submission, SubmissionItem item, DecisionRequest request, string reviewer, DateTime atUtc)
    {
        switch (request.Outcome)
        {
            case ItemOutcome.NewConcept:
                if (string.IsNullOrWhiteSpace(request.Type) || string.IsNullOrWhiteSpace(request.Title))
                {
                    return new WriteResult(false, "A new concept needs a type and a title.");
                }

                var created = ConceptWriter.Create(
                    bundleRoot, request.Type.Trim(), request.Title.Trim(), request.Description?.Trim() ?? "", Clean(request.Body) ?? item.Content,
                    tags: null, submission.By, atUtc, status: "stable", dedupeOnCollision: false, addAgentAuthoredTag: false, verifiedBy: reviewer);
                return created is { Success: false, Message: "Concept already exists" }
                    ? new WriteResult(false, $"'{created.ConceptId}' already exists. Update it instead, or choose another title.")
                    : created;

            case ItemOutcome.UpdateConcept:
                if (string.IsNullOrWhiteSpace(request.Concept) || string.IsNullOrWhiteSpace(request.Body))
                {
                    return new WriteResult(false, "Choose the concept to update and its new text.");
                }

                return ChangeAndApprove(bundleRoot, request.Concept.Trim(), reviewer, atUtc,
                    () => ConceptWriter.UpdateBody(bundleRoot, request.Concept.Trim(), request.Body, submission.By, atUtc));

            case ItemOutcome.Link:
                if (string.IsNullOrWhiteSpace(request.Concept) || string.IsNullOrWhiteSpace(request.LinkTo))
                {
                    return new WriteResult(false, "Choose the concepts to link.");
                }

                return ChangeAndApprove(bundleRoot, request.Concept.Trim(), reviewer, atUtc, () => ConceptWriter.AddLink(
                    bundleRoot, request.Concept.Trim(), request.LinkTo.Trim(), Clean(request.LinkText) ?? request.LinkTo.Trim(),
                    Clean(request.Section) ?? "Related", submission.By, atUtc));

            case ItemOutcome.Record:
                ConceptLog.Append(bundleRoot, $"**Record** — kept item {item.Id} of submission {submission.Id} ({OneLine(item.Title)}) on record (by {reviewer}).", atUtc);
                return new WriteResult(true, "Recorded.");

            default:
                return new WriteResult(true, "Decided.");
        }
    }

    private static WriteResult ChangeAndApprove(string bundleRoot, string id, string reviewer, DateTime atUtc, Func<WriteResult> change)
    {
        var wasApproved = File.Exists(Path.Combine(bundleRoot, id + ".md"))
            && BundleLoader.LoadBundle(bundleRoot).Concepts.TryGetValue(id, out var before)
            && string.Equals(before.Status, "stable", StringComparison.OrdinalIgnoreCase);

        var result = change();
        if (!result.Success)
        {
            return result;
        }

        // Approving a concept that was a draft would approve whatever else is unreviewed in it.
        return wasApproved ? ConceptWriter.UpdateStatus(bundleRoot, id, "stable", reviewer, atUtc) with { ConceptId = id } : result with { ConceptId = id };
    }

    private static SubmissionResult Save(
        string bundleRoot, Submission submission, string actor, DateTime atUtc, string action, string summary, string? detail, string? concept = null)
    {
        var path = PathOf(bundleRoot, submission.Id);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(submission, Json));
        File.Move(temporary, path, overwrite: true);

        var message = action switch
        {
            "submit" => $"Submitted {submission.Id}.",
            "decide" => "Decision recorded.",
            _ => "Saved.",
        };

        if (BundleHistory.IsOn(bundleRoot))
        {
            var relative = Path.GetRelativePath(bundleRoot, path).Replace('\\', '/');
            var problem = BundleHistory.Record(bundleRoot, [relative, "log.md"], actor, action, concept, summary, detail, atUtc);
            if (problem is not null)
            {
                message += $" It wasn't added to the bundle's history: {problem}";
            }
        }

        return new SubmissionResult(true, message, submission);
    }

    private static Submission? Read(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<Submission>(File.ReadAllText(path), Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool IsId(string id) =>
        id.Length == 14 && id.StartsWith("s-", StringComparison.Ordinal) && id[2..].All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static string Folder(string bundleRoot) => Path.Combine(bundleRoot, ".compendium", "submissions");

    private static string PathOf(string bundleRoot, string id) => Path.Combine(Folder(bundleRoot), id + ".json");

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string OneLine(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string OutcomeVerb(ItemOutcome outcome) => outcome switch
    {
        ItemOutcome.NewConcept => "Accept as a new concept",
        ItemOutcome.UpdateConcept => "Accept as an update",
        ItemOutcome.Link => "Accept as a link",
        ItemOutcome.Record => "Keep on record",
        ItemOutcome.Rejected => "Reject",
        _ => "Ask for changes to",
    };
}
