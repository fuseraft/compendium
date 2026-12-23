using System.Text.Json.Serialization;

namespace Compendium.Web.Models;

public sealed class BookmarkItemDto
{
    [JsonPropertyName("concept")]
    public required string Concept { get; init; }

    /// <summary>Null when the concept no longer exists.</summary>
    [JsonPropertyName("title")]
    public string? Title { get; init; }

    [JsonPropertyName("at")]
    public required DateTimeOffset At { get; init; }
}

public sealed class BookmarkFolderDto
{
    [JsonPropertyName("id")]
    public required string Id { get; init; }

    [JsonPropertyName("name")]
    public required string Name { get; init; }

    [JsonPropertyName("owner")]
    public required string Owner { get; init; }

    [JsonPropertyName("sharedWith")]
    public required IReadOnlyList<string> SharedWith { get; init; }

    [JsonPropertyName("items")]
    public required IReadOnlyList<BookmarkItemDto> Items { get; init; }
}

public sealed class BookmarksDto
{
    [JsonPropertyName("folders")]
    public required IReadOnlyList<BookmarkFolderDto> Folders { get; init; }

    /// <summary>Folders other people share with you in this bundle.</summary>
    [JsonPropertyName("shared")]
    public required IReadOnlyList<BookmarkFolderDto> Shared { get; init; }
}

public sealed class BookmarkRequest
{
    /// <summary>toggle, create, rename, delete or share.</summary>
    [JsonPropertyName("action")]
    public string? Action { get; init; }

    [JsonPropertyName("folder")]
    public string? Folder { get; init; }

    [JsonPropertyName("concept")]
    public string? Concept { get; init; }

    [JsonPropertyName("name")]
    public string? Name { get; init; }

    [JsonPropertyName("people")]
    public IReadOnlyList<string>? People { get; init; }
}
