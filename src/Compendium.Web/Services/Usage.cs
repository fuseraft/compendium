using System.Text.Json;
using System.Text.Json.Serialization;

namespace Compendium.Web.Services;

/// <summary>How a concept was used in a month. People, other programs and the assistant are counted apart.</summary>
public sealed record ConceptUsage
{
    /// <summary>Opened by a person in the web UI.</summary>
    public int Views { get; init; }

    /// <summary>Read through the REST API, by a script, a tool or another assistant.</summary>
    public int ApiReads { get; init; }

    /// <summary>Read by the chat assistant while answering.</summary>
    public int AssistantReads { get; init; }

    /// <summary>Named in an answer the assistant gave.</summary>
    public int AssistantCited { get; init; }

    public ConceptUsage Add(ConceptUsage other) => new()
    {
        Views = Views + other.Views,
        ApiReads = ApiReads + other.ApiReads,
        AssistantReads = AssistantReads + other.AssistantReads,
        AssistantCited = AssistantCited + other.AssistantCited,
    };
}

/// <summary>A bundle's usage for one month.</summary>
public sealed record MonthUsage
{
    public Dictionary<string, ConceptUsage> Concepts { get; init; } = new(StringComparer.Ordinal);
    public int Searches { get; init; }
    public int SearchesWithoutResults { get; init; }

    /// <summary>What people searched for and didn't find, with counts; only kept when the server is set to.</summary>
    public Dictionary<string, int> Unanswered { get; init; } = new(StringComparer.Ordinal);
}

public enum UsageKind
{
    View,
    ApiRead,
    AssistantRead,
    AssistantCited,
}

/// <summary>
/// Counts of how a bundle's content is used, by month, with no record of who: enough to see what people rely on
/// and what they can't find, not to watch anyone. Kept under Compendium:DataPath, per bundle.
/// </summary>
public sealed class UsageStore(string? root, bool keepSearchText)
{
    public const int MaxUnanswered = 200;

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly Lock _gate = new();

    public bool Enabled => root is not null;

    public bool KeepsSearchText => keepSearchText;

    /// <summary>On unless Compendium:Usage:Enabled is false. Search text is only kept with Compendium:Usage:KeepSearchText.</summary>
    public static UsageStore FromConfiguration(IConfiguration config, string contentRoot)
    {
        var section = config.GetSection("Compendium:Usage");
        if (!section.GetValue("Enabled", true))
        {
            return new UsageStore(null, false);
        }

        var path = config["Compendium:DataPath"];
        var data = string.IsNullOrWhiteSpace(path) ? Path.Combine(contentRoot, "data") : Path.IsPathRooted(path) ? path : Path.Combine(contentRoot, path);
        return new UsageStore(Path.Combine(Path.GetFullPath(data), "usage"), section.GetValue("KeepSearchText", false));
    }

    public void Count(BundleEntry bundle, UsageKind kind, IEnumerable<string> concepts, DateTime atUtc)
    {
        var ids = concepts.Distinct(StringComparer.Ordinal).ToList();
        if (ids.Count == 0)
        {
            return;
        }

        var one = kind switch
        {
            UsageKind.View => new ConceptUsage { Views = 1 },
            UsageKind.ApiRead => new ConceptUsage { ApiReads = 1 },
            UsageKind.AssistantRead => new ConceptUsage { AssistantReads = 1 },
            _ => new ConceptUsage { AssistantCited = 1 },
        };
        Change(bundle, atUtc, month =>
        {
            foreach (var id in ids)
            {
                month.Concepts[id] = month.Concepts.TryGetValue(id, out var usage) ? usage.Add(one) : one;
            }

            return month;
        });
    }

    public void Search(BundleEntry bundle, string query, int hits, DateTime atUtc) =>
        Change(bundle, atUtc, month =>
        {
            var unanswered = month.Unanswered;
            var text = query.Trim().ToLowerInvariant();
            if (hits == 0 && keepSearchText && text.Length is > 0 and <= 100 && !text.Any(char.IsControl)
                && (unanswered.ContainsKey(text) || unanswered.Count < MaxUnanswered))
            {
                unanswered[text] = unanswered.GetValueOrDefault(text) + 1;
            }

            return month with { Searches = month.Searches + 1, SearchesWithoutResults = month.SearchesWithoutResults + (hits == 0 ? 1 : 0) };
        });

    /// <summary>The months from <paramref name="fromUtc"/> through <paramref name="toUtc"/>, added together.</summary>
    public MonthUsage Between(BundleEntry bundle, DateTime fromUtc, DateTime toUtc)
    {
        var total = new MonthUsage();
        lock (_gate)
        {
            for (var month = new DateTime(fromUtc.Year, fromUtc.Month, 1); month <= toUtc; month = month.AddMonths(1))
            {
                if (FileFor(bundle, month) is not { } path)
                {
                    break;
                }

                var usage = Read(path);
                foreach (var (id, counts) in usage.Concepts)
                {
                    total.Concepts[id] = total.Concepts.TryGetValue(id, out var sum) ? sum.Add(counts) : counts;
                }

                foreach (var (text, count) in usage.Unanswered)
                {
                    total.Unanswered[text] = total.Unanswered.GetValueOrDefault(text) + count;
                }

                total = total with { Searches = total.Searches + usage.Searches, SearchesWithoutResults = total.SearchesWithoutResults + usage.SearchesWithoutResults };
            }
        }

        return total;
    }

    private void Change(BundleEntry bundle, DateTime atUtc, Func<MonthUsage, MonthUsage> change)
    {
        if (FileFor(bundle, atUtc) is not { } path)
        {
            return;
        }

        lock (_gate)
        {
            var updated = change(Read(path));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temporary = path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(updated, Json));
            File.Move(temporary, path, overwrite: true);
        }
    }

    private static MonthUsage Read(string path)
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<MonthUsage>(File.ReadAllText(path), Json) ?? new MonthUsage() : new MonthUsage();
        }
        catch (JsonException)
        {
            return new MonthUsage();
        }
    }

    private string? FileFor(BundleEntry bundle, DateTime month) =>
        root is null ? null : Path.Combine(root, bundle.Id, $"{month:yyyy-MM}.json");
}
