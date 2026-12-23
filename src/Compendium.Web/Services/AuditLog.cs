using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Compendium.Web.Services;

/// <summary>One thing a person did or tried to do. Queries and questions are recorded as asked.</summary>
public sealed record AuditEvent
{
    [JsonPropertyName("at")] public required DateTimeOffset At { get; init; }
    [JsonPropertyName("actor")] public required string Actor { get; init; }
    [JsonPropertyName("action")] public required string Action { get; init; }
    [JsonPropertyName("outcome")] public string Outcome { get; init; } = "ok";
    [JsonPropertyName("bundle")] public string? Bundle { get; init; }
    [JsonPropertyName("target")] public string? Target { get; init; }
    [JsonPropertyName("detail")] public string? Detail { get; init; }
    [JsonPropertyName("ip")] public string? Ip { get; init; }
}

/// <summary>An append-only JSON Lines file per UTC day, for a log forwarder to ship to a SIEM.</summary>
public sealed class AuditLog
{
    private static readonly JsonSerializerOptions Json = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    private readonly Lock _gate = new();
    private readonly string? _directory;

    public AuditLog(string? directory)
    {
        if (directory is not null)
        {
            _directory = Path.GetFullPath(directory);
            Directory.CreateDirectory(_directory);
        }
    }

    public bool Enabled => _directory is not null;

    /// <summary>The audit log is on whenever sign-in is, and when a path is set.</summary>
    public static AuditLog FromConfiguration(IConfiguration config, AuthSettings auth, string contentRoot)
    {
        var path = config["Compendium:Audit:Path"];
        if (string.IsNullOrWhiteSpace(path))
        {
            return new AuditLog(auth.SignInRequired ? Path.Combine(contentRoot, "audit") : null);
        }

        return new AuditLog(Path.IsPathRooted(path) ? path : Path.Combine(contentRoot, path));
    }

    public void Write(AuditEvent entry)
    {
        if (_directory is null)
        {
            return;
        }

        var line = JsonSerializer.Serialize(entry, Json) + "\n";
        var path = FileFor(DateOnly.FromDateTime(entry.At.UtcDateTime));
        lock (_gate)
        {
            File.AppendAllText(path, line);
        }
    }

    /// <summary>A day's entries, newest first.</summary>
    public IReadOnlyList<AuditEvent> Read(DateOnly day, int max = 1000)
    {
        if (_directory is null || !File.Exists(FileFor(day)))
        {
            return [];
        }

        string[] lines;
        lock (_gate)
        {
            lines = File.ReadAllLines(FileFor(day));
        }

        var entries = new List<AuditEvent>();
        for (var i = lines.Length - 1; i >= 0 && entries.Count < max; i--)
        {
            try
            {
                if (JsonSerializer.Deserialize<AuditEvent>(lines[i], Json) is { } entry)
                {
                    entries.Add(entry);
                }
            }
            catch (JsonException)
            {
                // A line cut short by a crash shouldn't hide the rest of the day.
            }
        }

        return entries;
    }

    private string FileFor(DateOnly day) =>
        Path.Combine(_directory!, $"audit-{day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.jsonl");
}
