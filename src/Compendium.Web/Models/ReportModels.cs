using System.Text.Json.Serialization;
using Compendium.Web.Services;

namespace Compendium.Web.Models;

public sealed class ConceptReportDto
{
    [JsonPropertyName("id")]
    public required string Id { get; init; }

    [JsonPropertyName("title")]
    public required string Title { get; init; }

    [JsonPropertyName("status")]
    public required string Status { get; init; }

    /// <summary>Opened by people in the web UI.</summary>
    [JsonPropertyName("views")]
    public int Views { get; init; }

    /// <summary>Read through the API by scripts, tools or other assistants.</summary>
    [JsonPropertyName("apiReads")]
    public int ApiReads { get; init; }

    [JsonPropertyName("assistantReads")]
    public int AssistantReads { get; init; }

    [JsonPropertyName("assistantCited")]
    public int AssistantCited { get; init; }

    /// <summary>How many people have it bookmarked.</summary>
    [JsonPropertyName("savedBy")]
    public int SavedBy { get; init; }

    [JsonPropertyName("attention")]
    public required IReadOnlyList<string> Attention { get; init; }
}

public sealed class UnansweredSearchDto
{
    [JsonPropertyName("query")]
    public required string Query { get; init; }

    [JsonPropertyName("count")]
    public int Count { get; init; }
}

public sealed class ContentReportDto
{
    [JsonPropertyName("from")]
    public required DateTime From { get; init; }

    [JsonPropertyName("to")]
    public required DateTime To { get; init; }

    [JsonPropertyName("searches")]
    public int Searches { get; init; }

    [JsonPropertyName("searchesWithoutResults")]
    public int SearchesWithoutResults { get; init; }

    /// <summary>Searches that found nothing, when the server keeps search text.</summary>
    [JsonPropertyName("unanswered")]
    public required IReadOnlyList<UnansweredSearchDto> Unanswered { get; init; }

    [JsonPropertyName("concepts")]
    public required IReadOnlyList<ConceptReportDto> Concepts { get; init; }

    public static ContentReportDto Of(ContentReport report) => new()
    {
        From = report.From,
        To = report.To,
        Searches = report.Searches,
        SearchesWithoutResults = report.SearchesWithoutResults,
        Unanswered = [.. report.Unanswered.Select(u => new UnansweredSearchDto { Query = u.Query, Count = u.Count })],
        Concepts = [.. report.Concepts.Select(c => new ConceptReportDto
        {
            Id = c.Id,
            Title = c.Title,
            Status = c.Status,
            Views = c.Usage.Views,
            ApiReads = c.Usage.ApiReads,
            AssistantReads = c.Usage.AssistantReads,
            AssistantCited = c.Usage.AssistantCited,
            SavedBy = c.SavedBy,
            Attention = c.Attention,
        })],
    };
}
