using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Compendium.Okf;

public sealed class FormField
{
    public required string Name { get; init; }
    public string? Label { get; init; }

    /// <summary>text (the default), textarea, select or date.</summary>
    public string Kind { get; init; } = "text";

    public IReadOnlyList<string>? Options { get; init; }
    public bool Required { get; init; }
    public string? Help { get; init; }

    public string DisplayName => Label ?? Name;
}

/// <summary>A form a bundle's curators define in .compendium/forms/&lt;id&gt;.json, for submitting one kind of knowledge.</summary>
public sealed partial class BundleForm
{
    [JsonIgnore]
    public string Id { get; private set; } = "";

    public required string Title { get; init; }
    public string? Description { get; init; }

    /// <summary>The concept type the form's submissions usually become.</summary>
    public string? Type { get; init; }

    public required IReadOnlyList<FormField> Fields { get; init; }

    /// <summary>The field whose answer titles the submission; the first field when not set.</summary>
    [JsonPropertyName("title_field")]
    public string? TitleField { get; init; }

    /// <summary>Markdown with {{field}} placeholders. Without one, each answer is a line of its own.</summary>
    public string? Template { get; init; }

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    /// <summary>The bundle's forms, by id. A file that doesn't parse is left out.</summary>
    public static IReadOnlyList<BundleForm> Load(string bundleRoot)
    {
        var folder = Path.Combine(bundleRoot, ".compendium", "forms");
        if (!Directory.Exists(folder))
        {
            return [];
        }

        var forms = new List<BundleForm>();
        foreach (var file in Directory.EnumerateFiles(folder, "*.json").Order(StringComparer.Ordinal))
        {
            try
            {
                if (JsonSerializer.Deserialize<BundleForm>(File.ReadAllText(file), Json) is { Fields.Count: > 0 } form)
                {
                    form.Id = Path.GetFileNameWithoutExtension(file);
                    forms.Add(form);
                }
            }
            catch (JsonException)
            {
            }
        }

        return forms;
    }

    /// <summary>Why the answers can't be submitted, or null.</summary>
    public string? Check(IReadOnlyDictionary<string, string> answers)
    {
        foreach (var field in Fields)
        {
            var answer = answers.GetValueOrDefault(field.Name)?.Trim();
            if (field.Required && string.IsNullOrEmpty(answer))
            {
                return $"{field.DisplayName} is required.";
            }

            if (!string.IsNullOrEmpty(answer) && field.Kind == "select" && field.Options is { } options && !options.Contains(answer))
            {
                return $"{field.DisplayName} must be one of: {string.Join(", ", options)}.";
            }
        }

        return null;
    }

    /// <summary>The submission item the answers make.</summary>
    public NewItem ToItem(IReadOnlyDictionary<string, string> answers)
    {
        var kept = Fields.ToDictionary(f => f.Name, f => answers.GetValueOrDefault(f.Name)?.Trim() ?? "");
        var titleField = TitleField ?? Fields[0].Name;
        var title = kept.GetValueOrDefault(titleField) is { Length: > 0 } t ? t : Title;

        string content;
        if (Template is not null)
        {
            content = Placeholder().Replace(Template, m => kept.GetValueOrDefault(m.Groups[1].Value) ?? "");
        }
        else
        {
            var text = new StringBuilder();
            foreach (var field in Fields.Where(f => f.Name != titleField && kept[f.Name].Length > 0))
            {
                text.Append($"**{field.DisplayName}:** {kept[field.Name]}\n\n");
            }

            content = text.ToString();
        }

        return new NewItem(title, content.Trim().Length > 0 ? content.Trim() : title, Fields: kept);
    }

    [GeneratedRegex(@"\{\{\s*([A-Za-z0-9_\-]+)\s*\}\}")]
    private static partial Regex Placeholder();
}
