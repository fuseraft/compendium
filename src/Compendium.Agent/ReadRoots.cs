namespace Compendium.Agent;

/// <summary>The directories the agent's file tools may read, and the secret files they never read.</summary>
public sealed class ReadRoots
{
    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private readonly List<string> _roots;

    public ReadRoots(IEnumerable<string> roots)
    {
        _roots = roots
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Select(r => Path.TrimEndingDirectorySeparator(Real(Path.GetFullPath(r))))
            .Distinct(StringComparer.FromComparison(PathComparison))
            .ToList();
    }

    public IReadOnlyList<string> Roots => _roots;

    /// <summary>Resolves <paramref name="path"/> (relative paths against the first root) and returns it, or explains why it can't be read.</summary>
    public bool TryResolve(string path, out string fullPath, out string error)
    {
        fullPath = string.Empty;
        if (_roots.Count == 0)
        {
            error = "No directory is open to the file tools.";
            return false;
        }

        var candidate = Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(_roots[0], path));
        // A link inside a root can point anywhere, so the check is on where it leads.
        if (!IsUnderRoot(Real(candidate)))
        {
            error = $"{path} is outside the directories the agent may read ({string.Join(", ", _roots)}).";
            return false;
        }

        if (IsSecret(candidate))
        {
            error = $"{path} may hold secrets, so the agent doesn't read it.";
            return false;
        }

        fullPath = candidate;
        error = string.Empty;
        return true;
    }

    /// <summary>True for files that commonly hold credentials: .env files (but not .env.example) and private keys.</summary>
    public static bool IsSecret(string path)
    {
        var name = Path.GetFileName(path);
        if (name.Equals(".env.example", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return name.Equals(".env", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith(".env.", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(".pem", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(".key", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("id_rsa", StringComparison.Ordinal)
            || name.StartsWith("id_ecdsa", StringComparison.Ordinal)
            || name.StartsWith("id_ed25519", StringComparison.Ordinal);
    }

    private bool IsUnderRoot(string fullPath) =>
        _roots.Any(root =>
            fullPath.Equals(root, PathComparison)
            || fullPath.StartsWith(root + Path.DirectorySeparatorChar, PathComparison));

    // Follows links on every segment, so a linked parent directory is caught as well as a linked file.
    private static string Real(string fullPath)
    {
        var root = Path.GetPathRoot(fullPath) ?? string.Empty;
        var current = root;
        foreach (var part in fullPath[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, part);
            FileSystemInfo info = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
            if (info.LinkTarget is not null && info.ResolveLinkTarget(returnFinalTarget: true) is { } target)
            {
                current = target.FullName;
            }
        }

        return current;
    }
}
