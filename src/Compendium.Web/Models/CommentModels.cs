using System.Text.Json.Serialization;
using Compendium.Okf;

namespace Compendium.Web.Models;

public sealed class CommentReplyDto
{
    [JsonPropertyName("by")]
    public required string By { get; init; }

    [JsonPropertyName("at")]
    public required DateTimeOffset At { get; init; }

    [JsonPropertyName("text")]
    public required string Text { get; init; }
}

public sealed class CommentThreadDto
{
    [JsonPropertyName("id")]
    public required string Id { get; init; }

    [JsonPropertyName("concept")]
    public required string Concept { get; init; }

    /// <summary>comment, correction or review-request.</summary>
    [JsonPropertyName("kind")]
    public required string Kind { get; init; }

    /// <summary>open, resolved, accepted or declined.</summary>
    [JsonPropertyName("state")]
    public required string State { get; init; }

    [JsonPropertyName("by")]
    public required string By { get; init; }

    [JsonPropertyName("at")]
    public required DateTimeOffset At { get; init; }

    [JsonPropertyName("text")]
    public required string Text { get; init; }

    [JsonPropertyName("quote")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Quote { get; init; }

    [JsonPropertyName("suggestion")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Suggestion { get; init; }

    [JsonPropertyName("closedBy")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ClosedBy { get; init; }

    [JsonPropertyName("closedAt")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? ClosedAt { get; init; }

    [JsonPropertyName("replies")]
    public required IReadOnlyList<CommentReplyDto> Replies { get; init; }
}

public sealed class NewCommentRequest
{
    /// <summary>comment (the default), correction or review-request.</summary>
    [JsonPropertyName("kind")]
    public string? Kind { get; init; }

    [JsonPropertyName("text")]
    public string? Text { get; init; }

    [JsonPropertyName("quote")]
    public string? Quote { get; init; }

    [JsonPropertyName("suggestion")]
    public string? Suggestion { get; init; }
}

public sealed class CommentActionRequest
{
    /// <summary>reply, close or accept.</summary>
    [JsonPropertyName("action")]
    public string? Action { get; init; }

    [JsonPropertyName("text")]
    public string? Text { get; init; }
}

public static class CommentApiMapper
{
    public static CommentThreadDto ToDto(CommentThread thread) => new()
    {
        Id = thread.Id,
        Concept = thread.Concept,
        Kind = KindName(thread.Kind),
        State = thread.State.ToString().ToLowerInvariant(),
        By = thread.By,
        At = thread.At,
        Text = thread.Text,
        Quote = thread.Quote,
        Suggestion = thread.Suggestion,
        ClosedBy = thread.ClosedBy,
        ClosedAt = thread.ClosedAt,
        Replies = [.. thread.Replies.Select(r => new CommentReplyDto { By = r.By, At = r.At, Text = r.Text })],
    };

    public static string KindName(CommentKind kind) => kind switch
    {
        CommentKind.Correction => "correction",
        CommentKind.ReviewRequest => "review-request",
        _ => "comment",
    };

    public static CommentKind? ParseKind(string? kind) => (kind?.Trim().ToLowerInvariant() ?? "comment") switch
    {
        "comment" => CommentKind.Comment,
        "correction" => CommentKind.Correction,
        "review-request" => CommentKind.ReviewRequest,
        _ => null,
    };
}
