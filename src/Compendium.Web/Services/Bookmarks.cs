using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Compendium.Web.Services;

public sealed record BookmarkItem(string Concept, DateTimeOffset At);

/// <summary>A named list of a bundle's concepts that one person keeps, and may share with colleagues who can read the bundle.</summary>
public sealed record BookmarkFolder
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Owner { get; init; }
    public IReadOnlyList<string> SharedWith { get; init; } = [];
    public IReadOnlyList<BookmarkItem> Items { get; init; } = [];
}

/// <summary>
/// Bookmarks, kept by the server rather than in the bundle: they're personal, not knowledge. Each bundle has its own,
/// so a folder never mixes bundles, and sharing one can only reach people who can read that bundle anyway.
/// </summary>
public sealed class BookmarkStore(string? root)
{
    public const string DefaultFolder = "saved";
    public const int MaxFolders = 100;
    public const int MaxItems = 1000;
    public const int MaxShares = 50;

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly Lock _gate = new();

    public bool Enabled => root is not null;

    /// <summary>Bookmarks live under Compendium:DataPath, by default a <c>data</c> folder beside the app.</summary>
    public static BookmarkStore FromConfiguration(IConfiguration config, string contentRoot)
    {
        var path = config["Compendium:DataPath"];
        var data = string.IsNullOrWhiteSpace(path) ? Path.Combine(contentRoot, "data") : Path.IsPathRooted(path) ? path : Path.Combine(contentRoot, path);
        return new BookmarkStore(Path.Combine(Path.GetFullPath(data), "bookmarks"));
    }

    /// <summary>The user's folders in a bundle, always starting with Saved.</summary>
    public IReadOnlyList<BookmarkFolder> Folders(BundleEntry bundle, string actor)
    {
        lock (_gate)
        {
            return Read(bundle, actor);
        }
    }

    /// <summary>Folders other people share with this user in a bundle.</summary>
    public IReadOnlyList<BookmarkFolder> SharedWith(BundleEntry bundle, string actor)
    {
        var folder = BundleFolder(bundle);
        if (folder is null || !Directory.Exists(folder))
        {
            return [];
        }

        lock (_gate)
        {
            return [.. Directory.EnumerateFiles(folder, "*.json")
                .SelectMany(ReadFile)
                .Where(f => f.Owner != actor && f.SharedWith.Contains(actor, StringComparer.OrdinalIgnoreCase))
                .OrderBy(f => f.Owner, StringComparer.Ordinal).ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase)];
        }
    }

    /// <summary>How many people have each concept in a bundle in at least one of their folders.</summary>
    public IReadOnlyDictionary<string, int> PeopleSaving(BundleEntry bundle)
    {
        var folder = BundleFolder(bundle);
        if (folder is null || !Directory.Exists(folder))
        {
            return new Dictionary<string, int>();
        }

        lock (_gate)
        {
            return Directory.EnumerateFiles(folder, "*.json")
                .SelectMany(file => ReadFile(file).SelectMany(f => f.Items).Select(i => i.Concept).Distinct(StringComparer.Ordinal))
                .GroupBy(id => id, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        }
    }

    /// <summary>The folders, of the user's own, that hold the concept.</summary>
    public IReadOnlyList<string> FoldersHolding(BundleEntry bundle, string actor, string concept) =>
        [.. Folders(bundle, actor).Where(f => f.Items.Any(i => i.Concept == concept)).Select(f => f.Id)];

    public string? Toggle(BundleEntry bundle, string actor, string folderId, string concept, DateTime atUtc) =>
        Change(bundle, actor, folders =>
        {
            var index = folders.FindIndex(f => f.Id == folderId);
            if (index < 0)
            {
                return "No such folder.";
            }

            var folder = folders[index];
            if (folder.Items.Any(i => i.Concept == concept))
            {
                folders[index] = folder with { Items = [.. folder.Items.Where(i => i.Concept != concept)] };
                return null;
            }

            if (folder.Items.Count >= MaxItems)
            {
                return $"A folder holds at most {MaxItems:N0} items.";
            }

            folders[index] = folder with { Items = [new BookmarkItem(concept, new DateTimeOffset(atUtc, TimeSpan.Zero)), .. folder.Items] };
            return null;
        });

    public string? CreateFolder(BundleEntry bundle, string actor, string name, out string? id)
    {
        string? created = null;
        var problem = Change(bundle, actor, folders =>
        {
            if (CheckName(name) is { } bad)
            {
                return bad;
            }

            if (folders.Count >= MaxFolders)
            {
                return $"You can have at most {MaxFolders} folders here.";
            }

            created = "f-" + Guid.NewGuid().ToString("N")[..10];
            folders.Add(new BookmarkFolder { Id = created, Name = name.Trim(), Owner = actor });
            return null;
        });
        id = created;
        return problem;
    }

    public string? Rename(BundleEntry bundle, string actor, string folderId, string name) =>
        Change(bundle, actor, folders =>
            CheckName(name) ?? Update(folders, folderId, f => f.Id == DefaultFolder ? "Saved keeps its name." : null, f => f with { Name = name.Trim() }));

    public string? DeleteFolder(BundleEntry bundle, string actor, string folderId) =>
        Change(bundle, actor, folders =>
        {
            if (folderId == DefaultFolder)
            {
                return "Saved can't be deleted; remove its items instead.";
            }

            return folders.RemoveAll(f => f.Id == folderId) == 0 ? "No such folder." : null;
        });

    /// <summary>Replaces who the folder is shared with. The caller checks sign-in is on, since names mean nothing without it.</summary>
    public string? Share(BundleEntry bundle, string actor, string folderId, IEnumerable<string> people) =>
        Change(bundle, actor, folders =>
        {
            var names = people.Select(p => p.Trim()).Where(p => p.Length > 0 && p != actor).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (names.Count > MaxShares)
            {
                return $"Share a folder with at most {MaxShares} people.";
            }

            return names.FirstOrDefault(n => n.Length > 200 || n.Any(char.IsControl)) is { } bad
                ? $"'{bad[..Math.Min(bad.Length, 40)]}' isn't a user name."
                : Update(folders, folderId, _ => null, f => f with { SharedWith = names });
        });

    private static string? Update(List<BookmarkFolder> folders, string id, Func<BookmarkFolder, string?> check, Func<BookmarkFolder, BookmarkFolder> change)
    {
        var index = folders.FindIndex(f => f.Id == id);
        if (index < 0)
        {
            return "No such folder.";
        }

        if (check(folders[index]) is { } problem)
        {
            return problem;
        }

        folders[index] = change(folders[index]);
        return null;
    }

    private static string? CheckName(string name) =>
        string.IsNullOrWhiteSpace(name) ? "Give the folder a name."
        : name.Trim().Length > 100 || name.Any(char.IsControl) ? "Keep the name to one line of up to 100 characters."
        : null;

    private string? Change(BundleEntry bundle, string actor, Func<List<BookmarkFolder>, string?> change)
    {
        if (FileFor(bundle, actor) is not { } path)
        {
            return "Bookmarks are off on this server.";
        }

        lock (_gate)
        {
            var folders = Read(bundle, actor).ToList();
            if (change(folders) is { } problem)
            {
                return problem;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temporary = path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(folders, Json));
            File.Move(temporary, path, overwrite: true);
            return null;
        }
    }

    private List<BookmarkFolder> Read(BundleEntry bundle, string actor)
    {
        var folders = FileFor(bundle, actor) is { } path ? ReadFile(path).ToList() : [];
        if (folders.All(f => f.Id != DefaultFolder))
        {
            folders.Insert(0, new BookmarkFolder { Id = DefaultFolder, Name = "Saved", Owner = actor });
        }

        return folders;
    }

    private static IReadOnlyList<BookmarkFolder> ReadFile(string path)
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<List<BookmarkFolder>>(File.ReadAllText(path), Json) ?? [] : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private string? BundleFolder(BundleEntry bundle) => root is null ? null : Path.Combine(root, bundle.Id);

    // A hash keeps user names, which may be email addresses, out of file names.
    private string? FileFor(BundleEntry bundle, string actor) =>
        BundleFolder(bundle) is { } folder
            ? Path.Combine(folder, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(actor)))[..24] + ".json")
            : null;
}
