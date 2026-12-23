using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Compendium.Okf;

public enum CommentKind
{
    Comment,
    Correction,
    ReviewRequest,
}

public enum ThreadState
{
    Open,
    Resolved,
    Accepted,
    Declined,
}

public sealed record CommentReply(string By, DateTimeOffset At, string Text);

/// <summary>A comment on a concept, or on one passage of it, and the replies to it.</summary>
public sealed record CommentThread
{
    public required string Id { get; init; }
    public required string Concept { get; init; }
    public required CommentKind Kind { get; init; }
    public required string By { get; init; }
    public required DateTimeOffset At { get; init; }
    public required string Text { get; init; }

    /// <summary>The passage the comment is about, as the reader selected it.</summary>
    public string? Quote { get; init; }

    /// <summary>For a correction: the text to put in place of <see cref="Quote"/>.</summary>
    public string? Suggestion { get; init; }

    public ThreadState State { get; init; } = ThreadState.Open;
    public string? ClosedBy { get; init; }
    public DateTimeOffset? ClosedAt { get; init; }
    public IReadOnlyList<CommentReply> Replies { get; init; } = [];
}

public sealed record CommentResult(bool Success, string Message, CommentThread? Thread = null);

/// <summary>
/// Comments, suggested corrections and review requests, kept beside the bundle's concepts in
/// .compendium/comments/&lt;concept id&gt;.json. They never change a concept: accepting a correction
/// is an edit like any other, so the concept goes back to draft for review.
/// </summary>
public static partial class ConceptComments
{
    public const int MaxTextLength = 10_000;

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.KebabCaseLower) },
    };

    /// <summary>A concept's threads, oldest first.</summary>
    public static IReadOnlyList<CommentThread> For(string bundleRoot, string id) =>
        File.Exists(PathOf(bundleRoot, id)) is false ? [] : Read(PathOf(bundleRoot, id));

    /// <summary>Every open thread in the bundle, oldest first.</summary>
    public static IReadOnlyList<CommentThread> Open(string bundleRoot)
    {
        var folder = Path.Combine(bundleRoot, ".compendium", "comments");
        if (!Directory.Exists(folder))
        {
            return [];
        }

        return [.. Directory.EnumerateFiles(folder, "*.json", SearchOption.AllDirectories)
            .SelectMany(Read)
            .Where(t => t.State == ThreadState.Open)
            .OrderBy(t => t.At)];
    }

    public static CommentResult Add(
        string bundleRoot, string id, CommentKind kind, string text, string? quote, string? suggestion, string actor, DateTime atUtc)
    {
        if (Invalid(bundleRoot, id) is { } invalid)
        {
            return invalid;
        }

        if (!File.Exists(Path.Combine(bundleRoot, id + ".md")))
        {
            return new CommentResult(false, $"No concept with id '{id}'.");
        }

        quote = Clean(quote);
        suggestion = kind == CommentKind.Correction ? suggestion?.Trim() : null;
        if (string.IsNullOrWhiteSpace(text) && kind != CommentKind.Correction)
        {
            return new CommentResult(false, "Write a comment.");
        }

        if (kind == CommentKind.Correction && (quote is null || suggestion is null))
        {
            return new CommentResult(false, "A correction needs the passage to replace and the text to put in its place.");
        }

        if (TooLong(text, quote, suggestion) is { } tooLong)
        {
            return tooLong;
        }

        var thread = new CommentThread
        {
            Id = "c-" + Guid.NewGuid().ToString("N")[..12],
            Concept = id,
            Kind = kind,
            By = actor,
            At = new DateTimeOffset(atUtc, TimeSpan.Zero),
            Text = text?.Trim() ?? "",
            Quote = quote,
            Suggestion = suggestion,
        };

        var summary = kind switch
        {
            CommentKind.Correction => $"Suggest a correction to {id}",
            CommentKind.ReviewRequest => $"Request review of {id}",
            _ => $"Comment on {id}",
        };
        return Change(bundleRoot, id, actor, atUtc, "comment", summary, thread.Text, threads =>
        {
            if (kind == CommentKind.ReviewRequest)
            {
                ConceptLog.Append(bundleRoot, $"**Flag** — `{id}` flagged for review by {actor}: {OneLine(thread.Text)}", atUtc);
            }

            threads.Add(thread);
            return new CommentResult(true, "Comment added.", thread);
        });
    }

    public static CommentResult Reply(string bundleRoot, string id, string threadId, string text, string actor, DateTime atUtc)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return new CommentResult(false, "Write a reply.");
        }

        if (TooLong(text, null, null) is { } tooLong)
        {
            return tooLong;
        }

        return Update(bundleRoot, id, threadId, actor, atUtc, "reply", $"Reply on {id}", text, thread =>
            thread with { Replies = [.. thread.Replies, new CommentReply(actor, new DateTimeOffset(atUtc, TimeSpan.Zero), text.Trim())] });
    }

    /// <summary>Closes a thread. A correction closed this way is declined: the concept is left as it is.</summary>
    public static CommentResult Close(string bundleRoot, string id, string threadId, string? note, string actor, DateTime atUtc) =>
        Update(bundleRoot, id, threadId, actor, atUtc, "resolve", $"Resolve a comment on {id}", note, thread =>
            Closed(thread, thread.Kind == CommentKind.Correction ? ThreadState.Declined : ThreadState.Resolved, note, actor, atUtc));

    /// <summary>Applies a correction: its passage is replaced in the concept's body, which goes back to draft.</summary>
    public static CommentResult Accept(string bundleRoot, string id, string threadId, string actor, DateTime atUtc) =>
        Update(bundleRoot, id, threadId, actor, atUtc, "accept", $"Accept a correction to {id}", null, thread =>
        {
            if (thread.Kind != CommentKind.Correction || thread.Quote is null || thread.Suggestion is null)
            {
                throw new CommentException("Only a suggested correction can be accepted.");
            }

            var file = Path.Combine(bundleRoot, id + ".md");
            if (!File.Exists(file))
            {
                throw new CommentException($"No concept with id '{id}'.");
            }

            var (_, current) = OkfParser.ParseConcept(File.ReadAllText(file));
            var at = current.IndexOf(thread.Quote, StringComparison.Ordinal);
            if (at < 0 || current.IndexOf(thread.Quote, at + 1, StringComparison.Ordinal) >= 0)
            {
                throw new CommentException(at < 0
                    ? "The passage isn't in the concept as it is written now. Edit the concept by hand, then resolve the comment."
                    : "The passage appears more than once in the concept. Edit the concept by hand, then resolve the comment.");
            }

            var body = current[..at] + thread.Suggestion + current[(at + thread.Quote.Length)..];
            var edit = ConceptWriter.UpdateBody(bundleRoot, id, body, actor, atUtc);
            if (!edit.Success)
            {
                throw new CommentException(edit.Message);
            }

            return Closed(thread, ThreadState.Accepted, null, actor, atUtc);
        });

    private static CommentThread Closed(CommentThread thread, ThreadState state, string? note, string actor, DateTime atUtc)
    {
        var at = new DateTimeOffset(atUtc, TimeSpan.Zero);
        var replies = string.IsNullOrWhiteSpace(note) ? thread.Replies : [.. thread.Replies, new CommentReply(actor, at, note.Trim())];
        return thread with { State = state, ClosedBy = actor, ClosedAt = at, Replies = replies };
    }

    private static CommentResult Update(
        string bundleRoot, string id, string threadId, string actor, DateTime atUtc, string action, string summary, string? detail,
        Func<CommentThread, CommentThread> change)
    {
        if (Invalid(bundleRoot, id) is { } invalid)
        {
            return invalid;
        }

        return Change(bundleRoot, id, actor, atUtc, action, summary, detail, threads =>
        {
            var index = threads.FindIndex(t => t.Id == threadId);
            if (index < 0)
            {
                return new CommentResult(false, $"No comment '{threadId}' on '{id}'.");
            }

            if (threads[index].State != ThreadState.Open && action != "reply")
            {
                return new CommentResult(false, "That comment is already closed.");
            }

            try
            {
                threads[index] = change(threads[index]);
            }
            catch (CommentException e)
            {
                return new CommentResult(false, e.Message);
            }

            return new CommentResult(true, action switch
            {
                "accept" => "Correction accepted. The concept is a draft until it's reviewed again.",
                "resolve" => "Comment closed.",
                _ => "Reply added.",
            }, threads[index]);
        });
    }

    private static CommentResult Change(
        string bundleRoot, string id, string actor, DateTime atUtc, string action, string summary, string? detail,
        Func<List<CommentThread>, CommentResult> change) =>
        BundleHistory.Exclusive(bundleRoot, () =>
        {
            var path = PathOf(bundleRoot, id);
            var threads = File.Exists(path) ? Read(path).ToList() : [];
            var result = change(threads);
            if (!result.Success)
            {
                return result;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temporary = path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(new CommentFile { Threads = threads }, Json));
            File.Move(temporary, path, overwrite: true);

            if (BundleHistory.IsOn(bundleRoot))
            {
                var relative = Path.GetRelativePath(bundleRoot, path).Replace('\\', '/');
                var problem = BundleHistory.Record(bundleRoot, [relative, "log.md"], actor, action, id, summary, detail, atUtc);
                if (problem is not null)
                {
                    return result with { Message = $"{result.Message} It wasn't added to the bundle's history: {problem}" };
                }
            }

            return result;
        });

    private static IReadOnlyList<CommentThread> Read(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<CommentFile>(File.ReadAllText(path), Json)?.Threads ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static CommentResult? Invalid(string bundleRoot, string id)
    {
        if (string.IsNullOrWhiteSpace(id) || id.Contains("..") || id.Contains('\\') || id.StartsWith('/'))
        {
            return new CommentResult(false, $"'{id}' is not a valid concept id.");
        }

        var root = Path.GetFullPath(Path.Combine(bundleRoot, ".compendium", "comments")) + Path.DirectorySeparatorChar;
        return Path.GetFullPath(PathOf(bundleRoot, id)).StartsWith(root, StringComparison.Ordinal)
            ? null
            : new CommentResult(false, $"'{id}' resolves outside the bundle.");
    }

    private static CommentResult? TooLong(string? text, string? quote, string? suggestion) =>
        new[] { text, quote, suggestion }.Any(s => s?.Length > MaxTextLength)
            ? new CommentResult(false, $"Keep each part under {MaxTextLength:N0} characters.")
            : null;

    private static string PathOf(string bundleRoot, string id) => Path.Combine(bundleRoot, ".compendium", "comments", id + ".json");

    private static string? Clean(string? quote) => string.IsNullOrWhiteSpace(quote) ? null : quote.Trim();

    private static string OneLine(string text) => WhiteSpace().Replace(text, " ").Trim();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhiteSpace();

    private sealed class CommentFile
    {
        public List<CommentThread> Threads { get; init; } = [];
    }

    private sealed class CommentException(string message) : Exception(message);
}
