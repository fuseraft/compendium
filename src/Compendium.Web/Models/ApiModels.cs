using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Compendium.Okf;

namespace Compendium.Web.Models;

public sealed class BundleDto
{
    [JsonPropertyName("id")]
    public required string Id { get; init; }

    [JsonPropertyName("name")]
    public required string Name { get; init; }

    [JsonPropertyName("marking")]
    public string? Marking { get; init; }

    [JsonPropertyName("conceptCount")]
    public int ConceptCount { get; init; }
}

public sealed class ApiErrorResponse
{
    [JsonPropertyName("error")]
    public required string Error { get; init; }

    [JsonPropertyName("details")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Details { get; init; }

    [JsonPropertyName("id")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Id { get; init; }
}

public sealed class MessageResponse
{
    [JsonPropertyName("message")]
    public required string Message { get; init; }
}

public sealed class CreateConceptResponse
{
    [JsonPropertyName("id")]
    public required string Id { get; init; }

    [JsonPropertyName("message")]
    public required string Message { get; init; }
}

public sealed class CreateConceptRequest
{
    [JsonPropertyName("type")]
    public string? Type { get; init; }

    [JsonPropertyName("title")]
    public string? Title { get; init; }

    [JsonPropertyName("description")]
    public string? Description { get; init; }

    [JsonPropertyName("body")]
    public string? Body { get; init; }

    [JsonPropertyName("tags")]
    public string[]? Tags { get; init; }

    [JsonPropertyName("status")]
    public string? Status { get; init; }
}

public sealed class UpdateBodyRequest
{
    [JsonPropertyName("body")]
    public string? Body { get; init; }
}

public sealed class AddLinkRequest
{
    [JsonPropertyName("toId")]
    public string? ToId { get; init; }

    [JsonPropertyName("linkText")]
    public string? LinkText { get; init; }

    [JsonPropertyName("section")]
    public string? Section { get; init; }
}

public sealed class FlagRequest
{
    [JsonPropertyName("reason")]
    public string? Reason { get; init; }
}

public sealed class GeneratedInfoDto
{
    [JsonPropertyName("by")]
    public required string By { get; init; }

    [JsonPropertyName("at")]
    public required string At { get; init; }
}

public sealed class SourceDto
{
    [JsonPropertyName("id")]
    public required string Id { get; init; }

    [JsonPropertyName("resource")]
    public required string Resource { get; init; }

    [JsonPropertyName("title")]
    public required string Title { get; init; }
}

public sealed class LinkDto
{
    [JsonPropertyName("id")]
    public required string Id { get; init; }

    [JsonPropertyName("title")]
    public required string Title { get; init; }
}

public sealed class ConceptSummaryDto
{
    [JsonPropertyName("id")]
    public required string Id { get; init; }

    [JsonPropertyName("type")]
    public required string Type { get; init; }

    [JsonPropertyName("title")]
    public required string Title { get; init; }

    [JsonPropertyName("description")]
    public required string Description { get; init; }

    [JsonPropertyName("status")]
    public required string Status { get; init; }

    [JsonPropertyName("tags")]
    public required IReadOnlyList<string> Tags { get; init; }

    [JsonPropertyName("generated")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public GeneratedInfoDto? Generated { get; init; }
}

public sealed class ConceptDetailDto
{
    [JsonPropertyName("id")]
    public required string Id { get; init; }

    [JsonPropertyName("type")]
    public required string Type { get; init; }

    [JsonPropertyName("title")]
    public required string Title { get; init; }

    [JsonPropertyName("description")]
    public required string Description { get; init; }

    [JsonPropertyName("status")]
    public required string Status { get; init; }

    [JsonPropertyName("tags")]
    public required IReadOnlyList<string> Tags { get; init; }

    [JsonPropertyName("frontmatter")]
    public required object Frontmatter { get; init; }

    [JsonPropertyName("body")]
    public required string Body { get; init; }

    [JsonPropertyName("sources")]
    public required IReadOnlyList<SourceDto> Sources { get; init; }

    [JsonPropertyName("links")]
    public required IReadOnlyList<LinkDto> Links { get; init; }

    [JsonPropertyName("linkedFrom")]
    public IReadOnlyList<LinkDto> LinkedFrom { get; init; } = [];

    [JsonPropertyName("trust")]
    public string Trust { get; init; } = "";

    [JsonPropertyName("staleAfter")]
    public DateTimeOffset? StaleAfter { get; init; }

    [JsonPropertyName("stale")]
    public bool Stale { get; init; }
}

public sealed class SearchResultDto
{
    [JsonPropertyName("id")]
    public required string Id { get; init; }

    [JsonPropertyName("type")]
    public required string Type { get; init; }

    [JsonPropertyName("title")]
    public required string Title { get; init; }

    [JsonPropertyName("description")]
    public required string Description { get; init; }

    [JsonPropertyName("snippet")]
    public required string Snippet { get; init; }

    [JsonPropertyName("status")]
    public string Status { get; init; } = "";

    [JsonPropertyName("trust")]
    public string Trust { get; init; } = "";

    [JsonPropertyName("stale")]
    public bool Stale { get; init; }

    [JsonPropertyName("score")]
    public double Score { get; init; }

    [JsonPropertyName("matched")]
    public IReadOnlyList<string> Matched { get; init; } = [];
}

public sealed class SearchResponseDto
{
    [JsonPropertyName("query")]
    public required string Query { get; init; }

    [JsonPropertyName("count")]
    public required int Count { get; init; }

    [JsonPropertyName("results")]
    public required IReadOnlyList<SearchResultDto> Results { get; init; }
}

public static class ConceptApiMapper
{
    private static readonly Regex MarkdownLinkRegex = new(
        @"\[([^\]]*)\]\(([^)]+)\)",
        RegexOptions.Compiled);

    public static ConceptSummaryDto ToSummary(Concept concept) => new()
    {
        Id = concept.Id,
        Type = concept.Type,
        Title = concept.Title,
        Description = concept.Description,
        Status = concept.Status,
        Tags = ReadTags(concept.Frontmatter),
        Generated = ReadGenerated(concept.Frontmatter),
    };

    public static ConceptDetailDto ToDetail(Bundle bundle, Concept concept)
    {
        var sources = ReadSources(concept.Frontmatter);
        var links = ReadLinks(bundle, concept);

        return new ConceptDetailDto
        {
            Id = concept.Id,
            Type = concept.Type,
            Title = concept.Title,
            Description = concept.Description,
            Status = concept.Status,
            Tags = ReadTags(concept.Frontmatter),
            Frontmatter = NormalizeFrontmatter(concept.Frontmatter),
            Body = concept.Body.TrimStart('\n', '\r'),
            Sources = sources,
            Links = links,
            LinkedFrom = Links.Backlinks(bundle, concept.Id)
                .Select(id => new LinkDto { Id = id, Title = bundle.Concepts[id].Title })
                .ToList(),
            Trust = ConceptTrust.Label(ConceptTrust.Tier(concept)),
            StaleAfter = ConceptTrust.StaleAfter(concept),
            Stale = ConceptTrust.IsStale(concept, DateTimeOffset.UtcNow),
        };
    }

    public static SearchResultDto ToSearchResult(SearchHit hit, DateTimeOffset now) => new()
    {
        Id = hit.Concept.Id,
        Type = hit.Concept.Type,
        Title = hit.Concept.Title,
        Description = hit.Concept.Description,
        Snippet = Highlight(hit.Snippet, hit.MatchedTerms),
        Status = hit.Concept.Status,
        Trust = ConceptTrust.Label(ConceptTrust.Tier(hit.Concept)),
        Stale = ConceptTrust.IsStale(hit.Concept, now),
        Score = hit.Score,
        Matched = hit.MatchedTerms,
    };

    // The snippet is HTML: concept text is encoded and matched words are wrapped in <mark>.
    public static string Highlight(string snippet, IReadOnlyList<string> terms)
    {
        var sb = new System.Text.StringBuilder();
        var at = 0;
        foreach (Match word in WordRegex.Matches(snippet))
        {
            sb.Append(System.Net.WebUtility.HtmlEncode(snippet[at..word.Index]));
            var lower = word.Value.ToLowerInvariant();
            var hit = terms.Any(t => t == lower ||
                (t.Length >= 4 && lower.Length >= 4 && (lower.StartsWith(t, StringComparison.Ordinal) || t.StartsWith(lower, StringComparison.Ordinal))));
            var encoded = System.Net.WebUtility.HtmlEncode(word.Value);
            sb.Append(hit ? $"<mark>{encoded}</mark>" : encoded);
            at = word.Index + word.Length;
        }

        sb.Append(System.Net.WebUtility.HtmlEncode(snippet[at..]));
        return sb.ToString();
    }

    private static readonly Regex WordRegex = new(@"[\p{L}\p{N}]+", RegexOptions.Compiled);

    public static string AutoGenerateDescription(string? explicitDescription, string title, string body)
    {
        if (!string.IsNullOrWhiteSpace(explicitDescription))
        {
            return explicitDescription.Trim();
        }

        var fromBody = AutoDescription(body);
        return string.IsNullOrWhiteSpace(fromBody) ? title : fromBody;
    }

    public static string AutoDescription(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return string.Empty;
        }

        var lines = body.Replace("\r\n", "\n").Split('\n');
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.Length == 0)
            {
                continue;
            }

            if (line.StartsWith('#'))
            {
                continue;
            }

            return line.Length <= 240 ? line : line[..240].TrimEnd() + "...";
        }

        return string.Empty;
    }

    public static IReadOnlyList<string> ReadTags(IReadOnlyDictionary<string, object?> frontmatter)
    {
        if (!frontmatter.TryGetValue("tags", out var value) || value is null)
        {
            return [];
        }

        return value switch
        {
            IEnumerable<object?> list => list
                .Select(item => item?.ToString())
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Select(s => s!)
                .ToList(),
            string s when !string.IsNullOrWhiteSpace(s) => [s],
            _ => [],
        };
    }

    public static GeneratedInfoDto? ReadGenerated(IReadOnlyDictionary<string, object?> frontmatter)
    {
        if (!frontmatter.TryGetValue("generated", out var value) || value is null)
        {
            return null;
        }

        if (value is IDictionary<object, object?> dict)
        {
            var by = dict.TryGetValue("by", out var byVal) ? byVal?.ToString() : null;
            var at = dict.TryGetValue("at", out var atVal) ? atVal?.ToString() : null;
            if (!string.IsNullOrWhiteSpace(by) && !string.IsNullOrWhiteSpace(at))
            {
                return new GeneratedInfoDto { By = by, At = at };
            }
        }

        if (value is IDictionary<string, object?> stringDict)
        {
            var by = stringDict.TryGetValue("by", out var byVal) ? byVal?.ToString() : null;
            var at = stringDict.TryGetValue("at", out var atVal) ? atVal?.ToString() : null;
            if (!string.IsNullOrWhiteSpace(by) && !string.IsNullOrWhiteSpace(at))
            {
                return new GeneratedInfoDto { By = by, At = at };
            }
        }

        return null;
    }

    public static IReadOnlyList<SourceDto> ReadSources(IReadOnlyDictionary<string, object?> frontmatter)
    {
        if (!frontmatter.TryGetValue("sources", out var value) || value is null)
        {
            return [];
        }

        if (value is not IEnumerable<object?> list)
        {
            return [];
        }

        var results = new List<SourceDto>();
        foreach (var item in list)
        {
            if (item is IDictionary<object, object?> dict)
            {
                var id = dict.TryGetValue("id", out var idVal) ? idVal?.ToString() : null;
                var resource = dict.TryGetValue("resource", out var resVal) ? resVal?.ToString() : null;
                var title = dict.TryGetValue("title", out var titleVal) ? titleVal?.ToString() : null;
                if (!string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(resource))
                {
                    results.Add(new SourceDto
                    {
                        Id = id,
                        Resource = resource,
                        Title = title ?? string.Empty,
                    });
                }
            }
            else if (item is IDictionary<string, object?> stringDict)
            {
                var id = stringDict.TryGetValue("id", out var idVal) ? idVal?.ToString() : null;
                var resource = stringDict.TryGetValue("resource", out var resVal) ? resVal?.ToString() : null;
                var title = stringDict.TryGetValue("title", out var titleVal) ? titleVal?.ToString() : null;
                if (!string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(resource))
                {
                    results.Add(new SourceDto
                    {
                        Id = id,
                        Resource = resource,
                        Title = title ?? string.Empty,
                    });
                }
            }
        }

        return results;
    }

    public static IReadOnlyList<LinkDto> ReadLinks(Bundle bundle, Concept concept)
    {
        var results = new List<LinkDto>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (Match match in MarkdownLinkRegex.Matches(concept.Body))
        {
            var title = match.Groups[1].Value.Trim();
            var href = match.Groups[2].Value.Trim();
            var targetId = Links.ResolveLink(bundle, concept.Id, href);
            if (targetId is null)
            {
                continue;
            }

            if (!seen.Add(targetId))
            {
                continue;
            }

            var linkTitle = title;
            if (string.IsNullOrWhiteSpace(linkTitle) && bundle.Concepts.TryGetValue(targetId, out var target))
            {
                linkTitle = target.Title;
            }

            results.Add(new LinkDto
            {
                Id = targetId,
                Title = string.IsNullOrWhiteSpace(linkTitle) ? targetId : linkTitle,
            });
        }

        return results;
    }

    public static object NormalizeFrontmatter(IReadOnlyDictionary<string, object?> frontmatter)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (key, value) in frontmatter)
        {
            result[key] = NormalizeValue(value);
        }

        return result;
    }

    private static object? NormalizeValue(object? value)
    {
        return value switch
        {
            null => null,
            string or bool or int or long or float or double or decimal => value,
            IDictionary<object, object?> dict => dict.ToDictionary(
                kv => kv.Key?.ToString() ?? string.Empty,
                kv => NormalizeValue(kv.Value),
                StringComparer.Ordinal),
            IDictionary<string, object?> stringDict => stringDict.ToDictionary(
                kv => kv.Key,
                kv => NormalizeValue(kv.Value),
                StringComparer.Ordinal),
            IEnumerable<object?> list => list.Select(NormalizeValue).ToList(),
            JsonElement element => element.ValueKind switch
            {
                JsonValueKind.String => element.GetString(),
                JsonValueKind.Number => element.TryGetInt64(out var l) ? l : element.GetDouble(),
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                JsonValueKind.Null => null,
                _ => element.ToString(),
            },
            _ => value.ToString(),
        };
    }

}
