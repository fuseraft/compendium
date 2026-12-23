using System.Text.RegularExpressions;
using Compendium.Okf;

namespace Compendium.Web.Services;

/// <summary>A bundle the server can serve: its id in URLs and cookies, display name, folder, and the marking shown on every page.</summary>
public sealed record BundleEntry(string Id, string Name, string Root, string? Marking)
{
    /// <summary>The groups that hold each role here. Only read when sign-in is on.</summary>
    public BundleRoles Roles { get; init; } = BundleRoles.None;

    /// <summary>How restricted the bundle is, higher being more; sanitized copies are only released to a lower level.</summary>
    public int? Level { get; init; }

    /// <summary>The groups that approve sanitized copies of this bundle's content for a lower-level bundle.</summary>
    public IReadOnlyList<string> ReleaseAuthorities { get; init; } = [];
}

/// <summary>The bundles this server serves, each loaded once and shared by every user allowed to read it.</summary>
public sealed partial class BundleCatalog
{
    private readonly Lock _gate = new();
    private readonly List<BundleEntry> _entries = [];
    private readonly Dictionary<string, string> _realRoots = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Bundle> _loaded = new(StringComparer.Ordinal);

    public BundleCatalog(IEnumerable<BundleEntry> bundles, bool allowFolderAccess, bool fromBundleList = true)
    {
        AllowFolderAccess = allowFolderAccess;
        FromBundleList = fromBundleList;
        foreach (var bundle in bundles)
        {
            Add(bundle);
        }
    }

    /// <summary>Whether the UI may open, create and ingest from server folders by path. Off for a shared server.</summary>
    public bool AllowFolderAccess { get; }

    /// <summary>Whether the bundles came from <c>Compendium:Bundles</c> rather than the single <c>BundlePath</c>.</summary>
    public bool FromBundleList { get; }

    public IReadOnlyList<BundleEntry> Entries
    {
        get
        {
            lock (_gate)
            {
                return [.. _entries];
            }
        }
    }

    public static BundleCatalog FromConfiguration(IConfiguration config)
    {
        var section = config.GetSection("Compendium");
        var allowFolderAccess = section.GetValue("AllowFolderAccess", true);
        var bundles = new List<BundleEntry>();

        foreach (var child in section.GetSection("Bundles").GetChildren())
        {
            var path = child["Path"];
            if (string.IsNullOrWhiteSpace(path))
            {
                throw new InvalidOperationException($"Compendium:Bundles:{child.Key} has no Path.");
            }

            var root = Path.GetFullPath(path);
            var id = child["Id"] ?? IdFor(root, bundles.Select(b => b.Id));
            bundles.Add(new BundleEntry(id, child["Name"] ?? Path.GetFileName(root), root, NullIfBlank(child["Marking"]))
            {
                Roles = new BundleRoles(
                    AuthSettings.List(child, "Readers"),
                    AuthSettings.List(child, "Contributors"),
                    AuthSettings.List(child, "Reviewers"),
                    AuthSettings.List(child, "Curators")),
                Level = LevelOf(child),
                ReleaseAuthorities = AuthSettings.List(child, "ReleaseAuthorities"),
            });
        }

        var fromList = bundles.Count > 0;

        // The single-bundle setting from before Compendium:Bundles; a missing folder just means none is loaded yet.
        var legacy = section["BundlePath"];
        if (bundles.Count == 0 && !string.IsNullOrWhiteSpace(legacy) && Directory.Exists(legacy))
        {
            var root = Path.GetFullPath(legacy);
            bundles.Add(new BundleEntry(IdFor(root, []), Path.GetFileName(root), root, null));
        }

        return new BundleCatalog(bundles, allowFolderAccess, fromList);
    }

    private static int? LevelOf(IConfigurationSection bundle) =>
        bundle["Level"] is not { } value || string.IsNullOrWhiteSpace(value) ? null
        : int.TryParse(value.Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var level) ? level
        : throw new InvalidOperationException($"{bundle.Path}:Level '{value}' must be a whole number, higher for more restricted.");

    public BundleEntry? Find(string? id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return null;
        }

        lock (_gate)
        {
            return _entries.FirstOrDefault(e => e.Id == id);
        }
    }

    public Bundle Load(BundleEntry entry)
    {
        lock (_gate)
        {
            if (!_loaded.TryGetValue(entry.Id, out var bundle))
            {
                bundle = BundleLoader.LoadBundle(entry.Root);
                _loaded[entry.Id] = bundle;
            }

            return bundle;
        }
    }

    public void Reload(BundleEntry entry)
    {
        var bundle = BundleLoader.LoadBundle(entry.Root);
        lock (_gate)
        {
            _loaded[entry.Id] = bundle;
        }
    }

    /// <summary>Adds a folder opened from the UI, or returns the bundle already serving it.</summary>
    public BundleEntry OpenFolder(string path)
    {
        if (!AllowFolderAccess)
        {
            throw new InvalidOperationException("This server only serves the bundles in its configuration.");
        }

        var root = Path.GetFullPath(path);
        if (!Directory.Exists(root))
        {
            throw new InvalidOperationException($"Directory not found: {root}");
        }

        var real = BundlePaths.Real(root);
        lock (_gate)
        {
            var existing = _entries.FirstOrDefault(e => _realRoots[e.Id].Equals(real, BundlePaths.Comparison));
            if (existing is not null)
            {
                _loaded.Remove(existing.Id);
                return existing;
            }

            var entry = new BundleEntry(IdFor(root, _entries.Select(e => e.Id)), Path.GetFileName(root), root, null);
            Add(entry);
            return entry;
        }
    }

    private void Add(BundleEntry entry)
    {
        if (!IdPattern().IsMatch(entry.Id))
        {
            throw new InvalidOperationException(
                $"Bundle id '{entry.Id}' must be lowercase letters, digits and dashes, starting with a letter or digit.");
        }

        if (!Directory.Exists(entry.Root))
        {
            throw new InvalidOperationException($"Bundle '{entry.Id}': directory not found: {entry.Root}");
        }

        var real = BundlePaths.Real(entry.Root);
        lock (_gate)
        {
            if (_entries.Any(e => e.Id == entry.Id))
            {
                throw new InvalidOperationException($"Bundle id '{entry.Id}' is used twice.");
            }

            // A bundle inside another would be loaded, searched and read as part of the outer one.
            foreach (var other in _entries)
            {
                var otherReal = _realRoots[other.Id];
                if (BundlePaths.IsUnder(real, otherReal) || BundlePaths.IsUnder(otherReal, real))
                {
                    throw new InvalidOperationException(
                        $"Bundles '{entry.Id}' and '{other.Id}' overlap: one folder is inside the other. Each bundle needs a folder of its own.");
                }
            }

            _entries.Add(entry);
            _realRoots[entry.Id] = real;
        }
    }

    private static string IdFor(string root, IEnumerable<string> taken)
    {
        var slug = NonIdChars().Replace(Path.GetFileName(root).ToLowerInvariant(), "-").Trim('-');
        if (slug.Length == 0)
        {
            slug = "bundle";
        }

        var used = taken.ToHashSet(StringComparer.Ordinal);
        var id = slug;
        for (var n = 2; used.Contains(id); n++)
        {
            id = $"{slug}-{n}";
        }

        return id;
    }

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{0,63}$")]
    private static partial Regex IdPattern();

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonIdChars();
}
