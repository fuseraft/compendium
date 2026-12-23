using System.Text.Json;
using System.Text.Json.Serialization;

namespace Compendium.Okf;

public enum ReleaseState
{
    Pending,
    Approved,
    Rejected,
}

/// <summary>
/// A sanitized version of a concept, drafted for a bundle with a lower marking. It's kept in the source bundle,
/// with the restricted content it came from, until a release authority approves it.
/// </summary>
public sealed record Release
{
    public required string Id { get; init; }

    /// <summary>The concept in the source bundle the sanitized text was made from.</summary>
    public required string Source { get; init; }

    /// <summary>The id of the bundle it's meant for.</summary>
    public required string Target { get; init; }

    public required string Type { get; init; }
    public required string Title { get; init; }
    public string Description { get; init; } = "";
    public required string Body { get; init; }

    public required string By { get; init; }
    public required DateTimeOffset At { get; init; }
    public string? Note { get; init; }

    public ReleaseState State { get; init; } = ReleaseState.Pending;
    public string? DecidedBy { get; init; }
    public DateTimeOffset? DecidedAt { get; init; }
    public string? Reason { get; init; }

    /// <summary>The concept written in the target bundle once approved.</summary>
    public string? Released { get; init; }
}

public sealed record ReleaseResult(bool Success, string Message, Release? Release = null);

/// <summary>
/// Releases of sanitized content to a lower-marked bundle, kept in the source bundle's .compendium/releases/.
/// The target bundle gets nothing until a release authority approves, and then only the sanitized text and a
/// release id; which concept it came from stays in the source bundle.
/// </summary>
public static class Releases
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.KebabCaseLower) },
    };

    public static IReadOnlyList<Release> All(string sourceRoot)
    {
        var folder = Path.Combine(sourceRoot, ".compendium", "releases");
        return Directory.Exists(folder)
            ? [.. Directory.EnumerateFiles(folder, "r-*.json").Select(Read).OfType<Release>().OrderByDescending(r => r.At)]
            : [];
    }

    public static Release? Find(string sourceRoot, string id) =>
        IsId(id) && File.Exists(PathOf(sourceRoot, id)) ? Read(PathOf(sourceRoot, id)) : null;

    /// <summary>Drafts a release. The caller checks that the target's marking is lower and that the drafter may write there.</summary>
    public static ReleaseResult Propose(
        string sourceRoot, string sourceConcept, string target, string type, string title, string? description, string body, string? note,
        string actor, DateTime atUtc)
    {
        if (sourceConcept.Contains("..") || !File.Exists(Path.Combine(sourceRoot, sourceConcept + ".md")))
        {
            return new ReleaseResult(false, $"No concept with id '{sourceConcept}'.");
        }

        if (string.IsNullOrWhiteSpace(type) || string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(body))
        {
            return new ReleaseResult(false, "A sanitized copy needs a type, a title and its text.");
        }

        if (body.Length > Submissions.MaxContentLength)
        {
            return new ReleaseResult(false, $"Keep the text under {Submissions.MaxContentLength:N0} characters.");
        }

        var release = new Release
        {
            Id = "r-" + Guid.NewGuid().ToString("N")[..12],
            Source = sourceConcept,
            Target = target,
            Type = type.Trim(),
            Title = title.Trim(),
            Description = description?.Trim() ?? "",
            Body = body.Trim(),
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
            By = actor,
            At = new DateTimeOffset(atUtc, TimeSpan.Zero),
        };

        return BundleHistory.Exclusive(sourceRoot, () =>
            Save(sourceRoot, release, actor, atUtc, "release-draft", $"Draft a release of {sourceConcept} for {target}", release.Note));
    }

    /// <summary>
    /// Writes the sanitized copy into the target bundle, as the drafter's work approved by the release authority.
    /// The caller checks that the approver is a release authority for the source and didn't draft it.
    /// </summary>
    public static ReleaseResult Approve(string sourceRoot, string targetRoot, string id, string approver, DateTime atUtc) =>
        BundleHistory.Exclusive([sourceRoot, targetRoot], () =>
        {
            if (Find(sourceRoot, id) is not { State: ReleaseState.Pending } release)
            {
                return new ReleaseResult(false, $"No pending release '{id}'.");
            }

            var created = ConceptWriter.Create(
                targetRoot, release.Type, release.Title, release.Description, release.Body, tags: null, release.By, atUtc,
                status: "stable", dedupeOnCollision: false, addAgentAuthoredTag: false, verifiedBy: approver,
                extraFrontmatter: [$"released: {{ release: {release.Id}, by: {approver}, at: {atUtc:yyyy-MM-ddTHH:mm:ssZ} }}"]);
            if (!created.Success)
            {
                return new ReleaseResult(false, created.Message == "Concept already exists"
                    ? $"The target bundle already has '{created.ConceptId}'. Change the title, or reject the release."
                    : created.Message);
            }

            var approved = release with
            {
                State = ReleaseState.Approved,
                DecidedBy = approver,
                DecidedAt = new DateTimeOffset(atUtc, TimeSpan.Zero),
                Released = created.ConceptId,
            };
            ConceptLog.Append(sourceRoot, $"**Release** — a sanitized copy of `{release.Source}` was released to {release.Target} as {release.Id} (by {approver}).", atUtc);
            return Save(sourceRoot, approved, approver, atUtc, "release-approve", $"Release {release.Source} to {release.Target}", null, release.Source);
        });

    public static ReleaseResult Reject(string sourceRoot, string id, string reason, string approver, DateTime atUtc)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return new ReleaseResult(false, "Say why, so the drafter knows what to change.");
        }

        return BundleHistory.Exclusive(sourceRoot, () =>
            Find(sourceRoot, id) is not { State: ReleaseState.Pending } release
                ? new ReleaseResult(false, $"No pending release '{id}'.")
                : Save(sourceRoot, release with
                {
                    State = ReleaseState.Rejected,
                    DecidedBy = approver,
                    DecidedAt = new DateTimeOffset(atUtc, TimeSpan.Zero),
                    Reason = reason.Trim(),
                }, approver, atUtc, "release-reject", $"Reject the release of {release.Source} to {release.Target}", reason.Trim(), release.Source));
    }

    private static ReleaseResult Save(string sourceRoot, Release release, string actor, DateTime atUtc, string action, string summary, string? detail, string? concept = null)
    {
        var path = PathOf(sourceRoot, release.Id);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(release, Json));
        File.Move(temporary, path, overwrite: true);

        var message = release.State switch
        {
            ReleaseState.Approved => $"Released to {release.Target} as '{release.Released}'.",
            ReleaseState.Rejected => "Release rejected.",
            _ => "Drafted. A release authority reviews it before anything reaches the other bundle.",
        };

        if (BundleHistory.IsOn(sourceRoot))
        {
            var relative = Path.GetRelativePath(sourceRoot, path).Replace('\\', '/');
            var problem = BundleHistory.Record(sourceRoot, [relative, "log.md"], actor, action, concept ?? release.Source, summary, detail, atUtc);
            if (problem is not null)
            {
                message += $" It wasn't added to the bundle's history: {problem}";
            }
        }

        return new ReleaseResult(true, message, release);
    }

    private static Release? Read(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<Release>(File.ReadAllText(path), Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool IsId(string id) =>
        id.Length == 14 && id.StartsWith("r-", StringComparison.Ordinal) && id[2..].All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static string PathOf(string sourceRoot, string id) => Path.Combine(sourceRoot, ".compendium", "releases", id + ".json");
}
