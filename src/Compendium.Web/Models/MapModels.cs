using System.Text.Json.Serialization;
using Compendium.Okf;

namespace Compendium.Web.Models;

public sealed class MapNodeDto
{
    [JsonPropertyName("key")]
    public required string Key { get; init; }

    [JsonPropertyName("label")]
    public required string Label { get; init; }

    /// <summary>The concept describing the system, or null when only a data map names it.</summary>
    [JsonPropertyName("concept")]
    public string? Concept { get; init; }
}

public sealed class MapEdgeDto
{
    [JsonPropertyName("from")]
    public required string From { get; init; }

    [JsonPropertyName("to")]
    public required string To { get; init; }

    /// <summary>The concept that says data moves this way.</summary>
    [JsonPropertyName("via")]
    public required string Via { get; init; }

    [JsonPropertyName("title")]
    public required string Title { get; init; }

    [JsonPropertyName("purpose")]
    public required string Purpose { get; init; }

    [JsonPropertyName("evidence")]
    public required IReadOnlyList<string> Evidence { get; init; }

    [JsonPropertyName("trust")]
    public required string Trust { get; init; }

    public static MapEdgeDto Of(MapEdge e) => new()
    {
        From = e.From, To = e.To, Via = e.Via, Title = e.Title, Purpose = e.Purpose, Evidence = e.Evidence, Trust = e.Trust,
    };
}

public sealed class MapDto
{
    [JsonPropertyName("nodes")]
    public required IReadOnlyList<MapNodeDto> Nodes { get; init; }

    [JsonPropertyName("edges")]
    public required IReadOnlyList<MapEdgeDto> Edges { get; init; }
}

public sealed class MapPathsDto
{
    [JsonPropertyName("from")]
    public required string From { get; init; }

    [JsonPropertyName("to")]
    public required string To { get; init; }

    /// <summary>Each way data gets there, shortest first, as the steps it takes.</summary>
    [JsonPropertyName("paths")]
    public required IReadOnlyList<IReadOnlyList<MapEdgeDto>> Paths { get; init; }
}
