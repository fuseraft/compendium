namespace Compendium.Okf;

/// <summary>Path checks that follow links, so a link can't carry a read outside the directory it sits in.</summary>
public static class BundlePaths
{
    private const int MaxLinkDepth = 40;

    public static readonly StringComparison Comparison =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>The full path with every linked segment replaced by where it leads, without a trailing separator.</summary>
    public static string Real(string path) => Real(path, depth: 0);

    private static string Real(string path, int depth)
    {
        var fullPath = Path.GetFullPath(path);
        var root = Path.GetPathRoot(fullPath) ?? string.Empty;
        var current = root;
        foreach (var part in fullPath[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, part);
            FileSystemInfo info = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
            if (info.LinkTarget is not null && info.ResolveLinkTarget(returnFinalTarget: true) is { } target)
            {
                // The target is written as a path, and its own parents can be links too (/var on macOS).
                current = depth < MaxLinkDepth ? Real(target.FullName, depth + 1) : target.FullName;
            }
        }

        return Path.TrimEndingDirectorySeparator(current);
    }

    /// <summary>True when <paramref name="path"/> is <paramref name="root"/> or inside it; both must already be real paths.</summary>
    public static bool IsUnder(string path, string root) =>
        path.Equals(root, Comparison) || path.StartsWith(root + Path.DirectorySeparatorChar, Comparison);
}
