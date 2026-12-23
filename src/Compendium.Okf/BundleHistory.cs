using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace Compendium.Okf;

/// <summary>One commit that touched a concept or the bundle.</summary>
public sealed record HistoryEntry(string Commit, string Author, DateTimeOffset At, string Action, string Summary, string? Detail)
{
    public string ShortCommit => Commit.Length > 7 ? Commit[..7] : Commit;
}

public enum DiffKind
{
    Context,
    Added,
    Removed,
    Hunk,
}

public sealed record DiffLine(DiffKind Kind, string Text);

/// <summary>A concept that's gone from the bundle, and the commit that removed it.</summary>
public sealed record DeletedConcept(string Id, string Commit, string Author, DateTimeOffset At)
{
    /// <summary>The last version before it was deleted.</summary>
    public string LastVersion => Commit + "^";
}

/// <summary>
/// A bundle's history in git (SPEC.md §3 recommends a repository). With "history": "git" in
/// .compendium/config.json, each change Compendium writes is one commit of only the files it touched,
/// authored by whoever made the change, so edits made by hand or staged by someone else stay theirs.
/// </summary>
public static partial class BundleHistory
{
    public const string ActorTrailer = "Compendium-Actor";
    public const string ActionTrailer = "Compendium-Action";
    public const string ConceptTrailer = "Compendium-Concept";

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, object> Gates = new(StringComparer.Ordinal);

    /// <summary>Runs a change that spans bundles, taking their locks in one order so two such changes can't wait on each other.</summary>
    public static T Exclusive<T>(IEnumerable<string> bundleRoots, Func<T> change) =>
        bundleRoots.Select(Path.GetFullPath).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Reverse()
            .Aggregate(change, (inner, root) => () => Exclusive(root, inner))();

    /// <summary>Runs one change at a time per bundle, so a commit holds exactly the change it describes.</summary>
    public static T Exclusive<T>(string bundleRoot, Func<T> change)
    {
        lock (Gates.GetOrAdd(Path.GetFullPath(bundleRoot), _ => new object()))
        {
            return change();
        }
    }

    public static bool IsOn(string bundleRoot) => BundleConfig.Load(bundleRoot).KeepsGitHistory;

    /// <summary>Why history can't be kept or read for this bundle, or null when it can.</summary>
    public static string? Problem(string bundleRoot)
    {
        if (!IsOn(bundleRoot))
        {
            return "History is off for this bundle. Set \"history\": \"git\" in .compendium/config.json and make the folder a git repository.";
        }

        var result = Git(bundleRoot, ["rev-parse", "--is-inside-work-tree"]);
        if (result.NotInstalled)
        {
            return "History is on, but git isn't installed on this server.";
        }

        return result.Ok ? null : "History is on, but the bundle folder isn't in a git repository. Run git init in it.";
    }

    /// <summary>Commits <paramref name="paths"/> (relative to the bundle) as one change. Returns why it couldn't, or null.</summary>
    public static string? Record(
        string bundleRoot, IReadOnlyCollection<string> paths, string actor, string action, string? conceptId, string summary, string? detail, DateTime atUtc)
    {
        if (Problem(bundleRoot) is { } problem)
        {
            return problem;
        }

        // A path that never existed and isn't tracked would make git add fail; a deleted tracked one stages the deletion.
        var tracked = Git(bundleRoot, ["ls-files", "-z", "--", .. paths]).Output.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        var present = paths
            .Where(p => File.Exists(Path.Combine(bundleRoot, p)) || tracked.Contains(p))
            .Distinct()
            .ToList();
        if (present.Count == 0)
        {
            return null;
        }

        var add = Git(bundleRoot, ["add", "-A", "--", .. present]);
        if (!add.Ok)
        {
            return $"git add failed: {add.Error}";
        }

        if (Git(bundleRoot, ["diff", "--cached", "--quiet", "--", .. present]).Ok)
        {
            return null;
        }

        var message = new StringBuilder(summary).Append("\n\n");
        if (!string.IsNullOrWhiteSpace(detail))
        {
            message.Append(detail.Trim()).Append("\n\n");
        }

        message.Append($"{ActorTrailer}: {OneLine(actor)}\n{ActionTrailer}: {action}\n");
        if (conceptId is not null)
        {
            message.Append($"{ConceptTrailer}: {conceptId}\n");
        }

        var at = atUtc.ToString("yyyy-MM-ddTHH:mm:ssZ");
        var environment = new Dictionary<string, string>
        {
            ["GIT_AUTHOR_NAME"] = OneLine(actor),
            ["GIT_AUTHOR_EMAIL"] = EmailOf(actor),
            ["GIT_AUTHOR_DATE"] = at,
            ["GIT_COMMITTER_NAME"] = "Compendium",
            ["GIT_COMMITTER_EMAIL"] = "compendium@localhost",
            ["GIT_COMMITTER_DATE"] = at,
        };

        // Only these paths: whatever else someone has staged in the repository stays staged and uncommitted.
        var commit = Git(bundleRoot, ["commit", "--quiet", "--no-verify", "-F", "-", "--", .. present], message.ToString(), environment);
        return commit.Ok ? null : $"git commit failed: {commit.Error}";
    }

    /// <summary>The commits that changed a concept or recorded something about it, such as a flag or a comment, newest first.</summary>
    public static IReadOnlyList<HistoryEntry> Log(string bundleRoot, string id, int limit = 100) =>
        ReadLog(bundleRoot, limit, ["."], c => c.Paths.Contains(ConceptPath(id)) || c.Concept == id);

    /// <summary>The bundle's recent changes, newest first.</summary>
    public static IReadOnlyList<HistoryEntry> Recent(string bundleRoot, int limit = 50) => ReadLog(bundleRoot, limit, ["."], _ => true);

    /// <summary>A concept's text as of <paramref name="version"/>, or null when it didn't exist then.</summary>
    public static string? Read(string bundleRoot, string id, string version)
    {
        if (!IsVersion(version) || Problem(bundleRoot) is not null)
        {
            return null;
        }

        var result = Git(bundleRoot, ["show", $"{version}:./{ConceptPath(id)}"]);
        return result.Ok ? result.Output : null;
    }

    /// <summary>What <paramref name="version"/> changed in a concept.</summary>
    public static IReadOnlyList<DiffLine> Changes(string bundleRoot, string id, string version) =>
        IsVersion(version) && Problem(bundleRoot) is null
            ? ParseDiff(Git(bundleRoot, ["show", "--no-color", "--no-ext-diff", "--format=", "-U3", version, "--", ConceptPath(id)]).Output)
            : [];

    /// <summary>How the concept now differs from <paramref name="version"/>.</summary>
    public static IReadOnlyList<DiffLine> Compare(string bundleRoot, string id, string version) =>
        IsVersion(version) && Problem(bundleRoot) is null
            ? ParseDiff(Git(bundleRoot, ["diff", "--no-color", "--no-ext-diff", "-U3", version, "--", ConceptPath(id)]).Output)
            : [];

    /// <summary>Concepts that were deleted and haven't come back, most recently deleted first.</summary>
    public static IReadOnlyList<DeletedConcept> Deleted(string bundleRoot, int limit = 100)
    {
        if (Problem(bundleRoot) is not null)
        {
            return [];
        }

        var output = Git(bundleRoot, [
            "log", "--diff-filter=D", "--name-only", "--relative", "--no-renames",
            $"--format=%x1e%H%x1f%an%x1f%aI%x1f%(trailers:key={ActorTrailer},valueonly,separator=%x2c)", "--", "."]).Output;

        var deleted = new List<DeletedConcept>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var record in output.Split('\x1e', StringSplitOptions.RemoveEmptyEntries))
        {
            var lines = record.Split('\n');
            var fields = lines[0].Split('\x1f');
            if (fields.Length < 4 || !DateTimeOffset.TryParse(fields[2], out var at))
            {
                continue;
            }

            var author = string.IsNullOrWhiteSpace(fields[3]) ? fields[1] : fields[3].Trim();
            foreach (var path in lines.Skip(1).Select(l => l.Trim()).Where(IsConceptPath))
            {
                var id = path[..^".md".Length];
                if (seen.Add(id) && !File.Exists(Path.Combine(bundleRoot, path)))
                {
                    deleted.Add(new DeletedConcept(id, fields[0], author, at));
                }
            }

            if (deleted.Count >= limit)
            {
                break;
            }
        }

        return deleted;
    }

    /// <summary>A commit id, optionally with ^ for its parent. Nothing else reaches git as a revision.</summary>
    public static bool IsVersion(string? version) => version is not null && VersionPattern().IsMatch(version);

    private sealed record LoggedCommit(string? Concept, IReadOnlySet<string> Paths);

    private static IReadOnlyList<HistoryEntry> ReadLog(string bundleRoot, int limit, string[] paths, Func<LoggedCommit, bool> include)
    {
        if (Problem(bundleRoot) is not null)
        {
            return [];
        }

        // Fields end at \x1f and the message at \x1d; --name-only then lists the files, relative to the bundle.
        var format = "%x1e%H%x1f%an%x1f%aI%x1f%s%x1f" +
            $"%(trailers:key={ActorTrailer},valueonly,separator=%x2c)%x1f%(trailers:key={ActionTrailer},valueonly,separator=%x2c)%x1f" +
            $"%(trailers:key={ConceptTrailer},valueonly,separator=%x2c)%x1f%b%x1d";
        var output = Git(bundleRoot, ["log", "--no-renames", "--name-only", "--relative", $"--format={format}", "--", .. paths]).Output;

        var entries = new List<HistoryEntry>();
        foreach (var record in output.Split('\x1e', StringSplitOptions.RemoveEmptyEntries))
        {
            var end = record.IndexOf('\x1d');
            if (end < 0)
            {
                continue;
            }

            var fields = record[..end].Split('\x1f');
            if (fields.Length < 8 || !DateTimeOffset.TryParse(fields[2], out var at))
            {
                continue;
            }

            var files = record[(end + 1)..].Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.Ordinal);
            var concept = string.IsNullOrWhiteSpace(fields[6]) ? null : fields[6].Trim();
            if (!include(new LoggedCommit(concept, files)))
            {
                continue;
            }

            var author = string.IsNullOrWhiteSpace(fields[4]) ? fields[1] : fields[4].Trim();
            var action = string.IsNullOrWhiteSpace(fields[5]) ? "commit" : fields[5].Trim();
            var detail = string.Join('\n', fields[7].Split('\n').Where(l => !TrailerLine().IsMatch(l))).Trim();
            entries.Add(new HistoryEntry(fields[0], author, at, action, fields[3], detail.Length > 0 ? detail : null));
            if (entries.Count >= limit)
            {
                break;
            }
        }

        return entries;
    }

    private static IReadOnlyList<DiffLine> ParseDiff(string diff)
    {
        var lines = new List<DiffLine>();
        var inHunk = false;
        foreach (var raw in diff.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.StartsWith("@@", StringComparison.Ordinal))
            {
                inHunk = true;
                lines.Add(new DiffLine(DiffKind.Hunk, line));
            }
            else if (line.StartsWith("diff --git", StringComparison.Ordinal))
            {
                inHunk = false;
            }
            else if (inHunk && line.Length > 0)
            {
                switch (line[0])
                {
                    case '+':
                        lines.Add(new DiffLine(DiffKind.Added, line[1..]));
                        break;
                    case '-':
                        lines.Add(new DiffLine(DiffKind.Removed, line[1..]));
                        break;
                    case ' ':
                        lines.Add(new DiffLine(DiffKind.Context, line[1..]));
                        break;
                }
            }
        }

        return lines;
    }

    private static bool IsConceptPath(string path) =>
        path.EndsWith(".md", StringComparison.OrdinalIgnoreCase)
        && !path.StartsWith('.') && !path.Contains("/.", StringComparison.Ordinal)
        && Path.GetFileName(path) is not ("index.md" or "log.md");

    private static string ConceptPath(string id) => id + ".md";

    private static string OneLine(string value) => Regex.Replace(value, @"[\r\n<>]+", " ").Trim();

    private static string EmailOf(string actor)
    {
        var name = actor.Contains(':') ? actor[(actor.IndexOf(':') + 1)..] : actor;
        return name.Contains('@') && !name.Any(char.IsWhiteSpace) ? OneLine(name) : "compendium@localhost";
    }

    private sealed record GitResult(int ExitCode, string Output, string Error)
    {
        public bool Ok => ExitCode == 0;
        public bool NotInstalled => ExitCode == -1;
    }

    private static GitResult Git(string workingDirectory, IEnumerable<string> arguments, string? input = null, IReadOnlyDictionary<string, string>? environment = null)
    {
        var start = new ProcessStartInfo("git")
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        // The server commits for other people: never prompt, sign with someone's key, or read a pager.
        foreach (var setting in new[] { "commit.gpgsign=false", "core.quotepath=false", "core.pager=cat", "i18n.logOutputEncoding=UTF-8" })
        {
            start.ArgumentList.Add("-c");
            start.ArgumentList.Add(setting);
        }

        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        start.Environment["LC_ALL"] = "C";
        foreach (var (key, value) in environment ?? new Dictionary<string, string>())
        {
            start.Environment[key] = value;
        }

        Process process;
        try
        {
            process = Process.Start(start) ?? throw new InvalidOperationException("git didn't start.");
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return new GitResult(-1, "", "git isn't installed.");
        }

        using (process)
        {
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            using (var stdin = process.StandardInput)
            {
                if (input is not null)
                {
                    stdin.Write(input);
                }
            }

            if (!process.WaitForExit(Timeout))
            {
                process.Kill(entireProcessTree: true);
                return new GitResult(124, "", "git took too long.");
            }

            return new GitResult(process.ExitCode, output.Result, error.Result.Trim());
        }
    }

    [GeneratedRegex(@"^[0-9a-f]{7,40}\^?$")]
    private static partial Regex VersionPattern();

    [GeneratedRegex(@"^Compendium-[A-Za-z]+:\s")]
    private static partial Regex TrailerLine();
}
