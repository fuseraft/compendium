using System.Text.Json.Serialization;
using Compendium.Okf;

namespace Compendium.Web.Models;

public sealed class ReleaseDto
{
    [JsonPropertyName("id")]
    public required string Id { get; init; }

    /// <summary>The concept in this bundle the sanitized text was made from.</summary>
    [JsonPropertyName("source")]
    public required string Source { get; init; }

    /// <summary>The bundle it's for.</summary>
    [JsonPropertyName("target")]
    public required string Target { get; init; }

    [JsonPropertyName("type")]
    public required string Type { get; init; }

    [JsonPropertyName("title")]
    public required string Title { get; init; }

    [JsonPropertyName("description")]
    public required string Description { get; init; }

    [JsonPropertyName("body")]
    public required string Body { get; init; }

    [JsonPropertyName("by")]
    public required string By { get; init; }

    [JsonPropertyName("at")]
    public required DateTimeOffset At { get; init; }

    [JsonPropertyName("note")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Note { get; init; }

    /// <summary>pending, approved or rejected.</summary>
    [JsonPropertyName("state")]
    public required string State { get; init; }

    [JsonPropertyName("decidedBy")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? DecidedBy { get; init; }

    [JsonPropertyName("decidedAt")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? DecidedAt { get; init; }

    [JsonPropertyName("reason")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Reason { get; init; }

    /// <summary>The concept written in the target bundle.</summary>
    [JsonPropertyName("released")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Released { get; init; }

    public static ReleaseDto From(Release release) => new()
    {
        Id = release.Id,
        Source = release.Source,
        Target = release.Target,
        Type = release.Type,
        Title = release.Title,
        Description = release.Description,
        Body = release.Body,
        By = release.By,
        At = release.At,
        Note = release.Note,
        State = release.State.ToString().ToLowerInvariant(),
        DecidedBy = release.DecidedBy,
        DecidedAt = release.DecidedAt,
        Reason = release.Reason,
        Released = release.Released,
    };
}

public sealed class NewReleaseRequest
{
    [JsonPropertyName("concept")]
    public string? Concept { get; init; }

    [JsonPropertyName("target")]
    public string? Target { get; init; }

    [JsonPropertyName("type")]
    public string? Type { get; init; }

    [JsonPropertyName("title")]
    public string? Title { get; init; }

    [JsonPropertyName("description")]
    public string? Description { get; init; }

    [JsonPropertyName("body")]
    public string? Body { get; init; }

    [JsonPropertyName("note")]
    public string? Note { get; init; }
}

public sealed class ReleaseDecisionRequest
{
    /// <summary>approve or reject.</summary>
    [JsonPropertyName("action")]
    public string? Action { get; init; }

    [JsonPropertyName("reason")]
    public string? Reason { get; init; }
}
