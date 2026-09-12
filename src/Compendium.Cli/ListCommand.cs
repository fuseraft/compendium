using System.Collections;
using System.Text.Json;
using Compendium.Okf;

namespace Compendium.Cli;

public static class ListCommand
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
    };

    public static Task<int> RunAsync(string[] args)
    {
        var bundlePath = ParseOption(args, "--bundle");
        var type = ParseOption(args, "--type");
        var status = ParseOption(args, "--status");
        var tag = ParseOption(args, "--tag");
        var format = ParseOption(args, "--format") ?? "text";

        if (bundlePath is null)
        {
            Console.WriteLine("Usage: compendium list --bundle <path> [--type <type>] [--status <status>] [--tag <tag>] [--format text|json]");
            return Task.FromResult(1);
        }

        if (!Directory.Exists(bundlePath))
        {
            Console.WriteLine($"Bundle not found: {bundlePath}");
            return Task.FromResult(1);
        }

        if (!string.Equals(format, "text", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(format, "json", StringComparison.OrdinalIgnoreCase))
        {
            Console.WriteLine("Format must be 'text' or 'json'.");
            return Task.FromResult(1);
        }

        var bundle = BundleLoader.LoadBundle(bundlePath);
        var matches = FilterConcepts(bundle.Concepts.Values, type, status, tag);

        if (string.Equals(format, "json", StringComparison.OrdinalIgnoreCase))
        {
            Console.WriteLine(FormatJson(matches));
        }
        else
        {
            Console.WriteLine(FormatText(matches));
        }

        return Task.FromResult(0);
    }

    public static IReadOnlyList<Concept> FilterConcepts(
        IEnumerable<Concept> concepts,
        string? type = null,
        string? status = null,
        string? tag = null)
    {
        return concepts
            .Where(c => type is null || string.Equals(c.Type, type, StringComparison.OrdinalIgnoreCase))
            .Where(c => status is null || string.Equals(c.Status, status, StringComparison.OrdinalIgnoreCase))
            .Where(c => tag is null || ReadTags(c.Frontmatter)
                .Any(t => string.Equals(t, tag, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(c => c.Id, StringComparer.Ordinal)
            .ToList();
    }

    public static string FormatText(IEnumerable<Concept> concepts)
    {
        var matches = concepts
            .OrderBy(c => c.Id, StringComparer.Ordinal)
            .Select(c => $"{c.Id}: {c.Title} (status: {c.Status})")
            .ToList();

        if (matches.Count == 0)
        {
            return "No concepts found.";
        }

        return string.Join('\n', matches) + $"\n{matches.Count} concept(s).";
    }

    public static string FormatJson(IEnumerable<Concept> concepts)
    {
        var payload = concepts
            .OrderBy(c => c.Id, StringComparer.Ordinal)
            .Select(ToJsonObject)
            .ToList();

        return JsonSerializer.Serialize(payload, JsonOptions);
    }

    public static IReadOnlyList<string> ReadTags(IReadOnlyDictionary<string, object?> frontmatter)
    {
        if (!frontmatter.TryGetValue("tags", out var value) || value is null)
        {
            return [];
        }

        return value switch
        {
            // Avoid matching string (IEnumerable<char>) before the plain-string case.
            string s when !string.IsNullOrWhiteSpace(s) => [s],
            IEnumerable<object?> list => list
                .Select(item => item?.ToString())
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Select(s => s!)
                .ToList(),
            IEnumerable enumerable => enumerable
                .Cast<object?>()
                .Select(item => item?.ToString())
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Select(s => s!)
                .ToList(),
            _ => [],
        };
    }

    private static Dictionary<string, object?> ToJsonObject(Concept concept)
    {
        var result = new Dictionary<string, object?>();
        foreach (var (key, value) in concept.Frontmatter)
        {
            result[key] = ToJsonValue(value);
        }

        result["id"] = concept.Id;
        return result;
    }

    /// <summary>
    /// Convert YamlDotNet dynamic types (Dictionary&lt;object, object&gt;, List&lt;object&gt;,
    /// etc.) into System.Text.Json-serializable shapes. Nested maps come back with
    /// non-string object keys, which STJ cannot serialize directly.
    /// </summary>
    internal static object? ToJsonValue(object? value)
    {
        if (value is null)
        {
            return null;
        }

        switch (value)
        {
            case string:
            case bool:
            case byte:
            case sbyte:
            case short:
            case ushort:
            case int:
            case uint:
            case long:
            case ulong:
            case float:
            case double:
            case decimal:
                return value;
            case DateTime dt:
                return dt.ToString("O");
            case DateTimeOffset dto:
                return dto.ToString("O");
        }

        // YamlDotNet nested maps deserialize as Dictionary<object, object>.
        if (value is IDictionary dictionary)
        {
            var map = new Dictionary<string, object?>();
            foreach (DictionaryEntry entry in dictionary)
            {
                var key = entry.Key?.ToString() ?? string.Empty;
                map[key] = ToJsonValue(entry.Value);
            }

            return map;
        }

        // Nested sequences deserialize as List<object>.
        if (value is IEnumerable enumerable and not string)
        {
            var list = new List<object?>();
            foreach (var item in enumerable)
            {
                list.Add(ToJsonValue(item));
            }

            return list;
        }

        return value.ToString();
    }

    private static string? ParseOption(string[] cliArgs, string name)
    {
        for (var i = 0; i < cliArgs.Length - 1; i++)
        {
            if (cliArgs[i] == name)
            {
                return cliArgs[i + 1];
            }
        }

        return null;
    }
}
