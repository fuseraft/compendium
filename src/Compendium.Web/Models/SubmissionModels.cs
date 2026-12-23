using System.Text.Json.Serialization;
using Compendium.Okf;

namespace Compendium.Web.Models;

public sealed class ItemDecisionDto
{
    /// <summary>new-concept, update-concept, link, record, rejected or changes-requested.</summary>
    [JsonPropertyName("outcome")]
    public required string Outcome { get; init; }

    [JsonPropertyName("by")]
    public required string By { get; init; }

    [JsonPropertyName("at")]
    public required DateTimeOffset At { get; init; }

    [JsonPropertyName("reason")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Reason { get; init; }

    /// <summary>The concept the item created or changed.</summary>
    [JsonPropertyName("concept")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Concept { get; init; }
}

public sealed class SubmissionItemDto
{
    [JsonPropertyName("id")]
    public required string Id { get; init; }

    [JsonPropertyName("title")]
    public required string Title { get; init; }

    [JsonPropertyName("content")]
    public required string Content { get; init; }

    [JsonPropertyName("source")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Source { get; init; }

    [JsonPropertyName("fields")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, string>? Fields { get; init; }

    [JsonPropertyName("decision")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ItemDecisionDto? Decision { get; init; }
}

public sealed class SubmissionDto
{
    [JsonPropertyName("id")]
    public required string Id { get; init; }

    [JsonPropertyName("title")]
    public required string Title { get; init; }

    [JsonPropertyName("by")]
    public required string By { get; init; }

    [JsonPropertyName("at")]
    public required DateTimeOffset At { get; init; }

    /// <summary>open, changes-requested, closed or withdrawn.</summary>
    [JsonPropertyName("state")]
    public required string State { get; init; }

    [JsonPropertyName("note")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Note { get; init; }

    [JsonPropertyName("form")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Form { get; init; }

    [JsonPropertyName("items")]
    public required IReadOnlyList<SubmissionItemDto> Items { get; init; }

    [JsonPropertyName("messages")]
    public required IReadOnlyList<CommentReplyDto> Messages { get; init; }
}

public sealed class NewSubmissionItemRequest
{
    [JsonPropertyName("title")]
    public string? Title { get; init; }

    [JsonPropertyName("content")]
    public string? Content { get; init; }
}

public sealed class NewSubmissionRequest
{
    [JsonPropertyName("title")]
    public string? Title { get; init; }

    [JsonPropertyName("note")]
    public string? Note { get; init; }

    [JsonPropertyName("items")]
    public IReadOnlyList<NewSubmissionItemRequest>? Items { get; init; }

    /// <summary>A form's id, with its answers in <see cref="Fields"/>, instead of items.</summary>
    [JsonPropertyName("form")]
    public string? Form { get; init; }

    [JsonPropertyName("fields")]
    public IReadOnlyDictionary<string, string>? Fields { get; init; }
}

public sealed class SubmissionActionRequest
{
    /// <summary>decide, revise, withdraw or message.</summary>
    [JsonPropertyName("action")]
    public string? Action { get; init; }

    [JsonPropertyName("item")]
    public string? Item { get; init; }

    /// <summary>For decide: new-concept, update-concept, link, record, rejected or changes-requested.</summary>
    [JsonPropertyName("outcome")]
    public string? Outcome { get; init; }

    [JsonPropertyName("reason")]
    public string? Reason { get; init; }

    [JsonPropertyName("type")]
    public string? Type { get; init; }

    [JsonPropertyName("title")]
    public string? Title { get; init; }

    [JsonPropertyName("description")]
    public string? Description { get; init; }

    [JsonPropertyName("body")]
    public string? Body { get; init; }

    [JsonPropertyName("concept")]
    public string? Concept { get; init; }

    [JsonPropertyName("linkTo")]
    public string? LinkTo { get; init; }

    [JsonPropertyName("linkText")]
    public string? LinkText { get; init; }

    [JsonPropertyName("section")]
    public string? Section { get; init; }

    /// <summary>For revise: the item's new text. For message: the message.</summary>
    [JsonPropertyName("text")]
    public string? Text { get; init; }
}

public static class SubmissionApiMapper
{
    public static SubmissionDto ToDto(Submission submission) => new()
    {
        Id = submission.Id,
        Title = submission.Title,
        By = submission.By,
        At = submission.At,
        State = Kebab(submission.State.ToString()),
        Note = submission.Note,
        Form = submission.Form,
        Items = [.. submission.Items.Select(i => new SubmissionItemDto
        {
            Id = i.Id,
            Title = i.Title,
            Content = i.Content,
            Source = i.Source,
            Fields = i.Fields,
            Decision = i.Decision is { } d ? new ItemDecisionDto { Outcome = Kebab(d.Outcome.ToString()), By = d.By, At = d.At, Reason = d.Reason, Concept = d.Concept } : null,
        })],
        Messages = [.. submission.Messages.Select(m => new CommentReplyDto { By = m.By, At = m.At, Text = m.Text })],
    };

    public static ItemOutcome? ParseOutcome(string? outcome) =>
        Enum.GetValues<ItemOutcome>().Cast<ItemOutcome?>().FirstOrDefault(o => Kebab(o!.Value.ToString()) == outcome?.Trim().ToLowerInvariant());

    private static string Kebab(string name) => System.Text.Json.JsonNamingPolicy.KebabCaseLower.ConvertName(name);
}
