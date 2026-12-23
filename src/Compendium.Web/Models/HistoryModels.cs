using System.Text.Json.Serialization;
using Compendium.Okf;

namespace Compendium.Web.Models;

public sealed class HistoryEntryDto
{
    [JsonPropertyName("version")]
    public required string Version { get; init; }

    [JsonPropertyName("author")]
    public required string Author { get; init; }

    [JsonPropertyName("at")]
    public required DateTimeOffset At { get; init; }

    [JsonPropertyName("action")]
    public required string Action { get; init; }

    [JsonPropertyName("summary")]
    public required string Summary { get; init; }

    [JsonPropertyName("detail")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Detail { get; init; }
}

public sealed class DeletedConceptDto
{
    [JsonPropertyName("id")]
    public required string Id { get; init; }

    [JsonPropertyName("deletedBy")]
    public required string DeletedBy { get; init; }

    [JsonPropertyName("deletedAt")]
    public required DateTimeOffset DeletedAt { get; init; }

    /// <summary>The version to restore it from: the one before it was deleted.</summary>
    [JsonPropertyName("lastVersion")]
    public required string LastVersion { get; init; }
}

public sealed class BundleHistoryDto
{
    [JsonPropertyName("changes")]
    public required IReadOnlyList<HistoryEntryDto> Changes { get; init; }

    [JsonPropertyName("deleted")]
    public required IReadOnlyList<DeletedConceptDto> Deleted { get; init; }
}

public sealed class DiffLineDto
{
    /// <summary>context, added, removed or hunk.</summary>
    [JsonPropertyName("kind")]
    public required string Kind { get; init; }

    [JsonPropertyName("text")]
    public required string Text { get; init; }
}

public sealed class ConceptVersionDto
{
    [JsonPropertyName("id")]
    public required string Id { get; init; }

    [JsonPropertyName("version")]
    public required string Version { get; init; }

    [JsonPropertyName("text")]
    public required string Text { get; init; }

    /// <summary>What this version changed.</summary>
    [JsonPropertyName("changes")]
    public required IReadOnlyList<DiffLineDto> Changes { get; init; }

    /// <summary>How the concept now differs from this version.</summary>
    [JsonPropertyName("comparedWithNow")]
    public required IReadOnlyList<DiffLineDto> ComparedWithNow { get; init; }
}

public sealed class RestoreRequest
{
    [JsonPropertyName("version")]
    public string? Version { get; init; }
}

public static class HistoryApiMapper
{
    public static HistoryEntryDto ToDto(HistoryEntry entry) => new()
    {
        Version = entry.Commit,
        Author = entry.Author,
        At = entry.At,
        Action = entry.Action,
        Summary = entry.Summary,
        Detail = entry.Detail,
    };

    public static DeletedConceptDto ToDto(DeletedConcept deleted) => new()
    {
        Id = deleted.Id,
        DeletedBy = deleted.Author,
        DeletedAt = deleted.At,
        LastVersion = deleted.LastVersion,
    };

    public static DiffLineDto ToDto(DiffLine line) => new() { Kind = line.Kind.ToString().ToLowerInvariant(), Text = line.Text };
}
