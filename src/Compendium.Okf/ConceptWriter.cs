using System.Text;
using System.Text.RegularExpressions;

namespace Compendium.Okf;

public sealed record WriteResult(bool Success, string Message, string? ConceptId = null);

// Writes concept files and log.md entries per SPEC.md. Agent-facing callers
// leave status at draft (dedupe on collision). The REST API may set status
// and reject collisions with 409 instead of auto-incrementing the slug.
public static class ConceptWriter
{
    private static readonly string[] ValidStatuses = ["draft", "stable", "deprecated"];

    public static WriteResult Create(
        string bundleRoot,
        string type,
        string title,
        string description,
        string body,
        IReadOnlyList<string>? tags,
        string actor,
        DateTime atUtc,
        string status = "draft",
        bool dedupeOnCollision = true,
        bool addAgentAuthoredTag = true,
        string? verifiedBy = null,
        IReadOnlyList<string>? extraFrontmatter = null) =>
        Recorded(bundleRoot, verifiedBy ?? actor, atUtc, "create", id => $"Create {id}", null,
            () => CreateCore(bundleRoot, type, title, description, body, tags, actor, atUtc, status, dedupeOnCollision, addAgentAuthoredTag, verifiedBy ?? actor, extraFrontmatter ?? []));

    private static WriteResult CreateCore(
        string bundleRoot,
        string type,
        string title,
        string description,
        string body,
        IReadOnlyList<string>? tags,
        string actor,
        DateTime atUtc,
        string status,
        bool dedupeOnCollision,
        bool addAgentAuthoredTag,
        string verifiedBy,
        IReadOnlyList<string> extraFrontmatter)
    {
        var normalizedStatus = string.IsNullOrWhiteSpace(status) ? "draft" : status.Trim().ToLowerInvariant();
        if (!ValidStatuses.Contains(normalizedStatus))
        {
            return new WriteResult(false,
                $"Invalid status '{status}'. Must be one of: {string.Join(", ", ValidStatuses)}.");
        }

        var baseId = $"{Pluralize(type)}/{Slugify(title)}";
        var id = baseId;
        var i = 2;
        while (true)
        {
            var validation = ValidateId(bundleRoot, id, out var candidatePath);
            if (!validation.Success)
            {
                return validation;
            }

            if (!File.Exists(candidatePath))
            {
                var allTags = new List<string>();
                if (addAgentAuthoredTag)
                {
                    allTags.Add("agent-authored");
                }

                if (tags is not null)
                {
                    allTags.AddRange(tags);
                }

                Directory.CreateDirectory(Path.GetDirectoryName(candidatePath)!);

                var sb = new StringBuilder();
                sb.AppendLine("---");
                sb.AppendLine($"type: {type}");
                sb.AppendLine($"title: {YamlString(title)}");
                sb.AppendLine($"description: {YamlString(description)}");
                sb.AppendLine($"tags: [{string.Join(", ", allTags)}]");
                sb.AppendLine($"status: {normalizedStatus}");
                sb.AppendLine($"generated: {{ by: {actor}, at: {atUtc:yyyy-MM-ddTHH:mm:ssZ} }}");
                if (normalizedStatus == "stable")
                {
                    sb.AppendLine($"verified: {{ by: {verifiedBy}, at: {atUtc:yyyy-MM-ddTHH:mm:ssZ} }}");
                }

                foreach (var line in extraFrontmatter)
                {
                    sb.AppendLine(line);
                }
                sb.AppendLine("---");
                sb.AppendLine();
                sb.AppendLine(body.TrimEnd('\n'));

                File.WriteAllText(candidatePath, sb.ToString());
                ConceptLog.Append(bundleRoot, $"**Creation** — created `{id}` (by {actor}).", atUtc);
                return new WriteResult(true, $"Created '{id}'.", id);
            }

            if (!dedupeOnCollision)
            {
                return new WriteResult(false, "Concept already exists", baseId);
            }

            id = $"{baseId}-{i}";
            i++;
        }
    }

    public static WriteResult UpdateBody(string bundleRoot, string id, string newBody, string actor, DateTime atUtc) =>
        Recorded(bundleRoot, actor, atUtc, "update", _ => $"Edit {id}", null, () => UpdateBodyCore(bundleRoot, id, newBody, actor, atUtc));

    private static WriteResult UpdateBodyCore(string bundleRoot, string id, string newBody, string actor, DateTime atUtc)
    {
        var validation = ValidateId(bundleRoot, id, out var path);
        if (!validation.Success)
        {
            return validation;
        }

        if (!File.Exists(path))
        {
            return new WriteResult(false, $"No concept with id '{id}'.", id);
        }

        var rawText = File.ReadAllText(path);
        var lines = rawText.Split('\n');
        if (lines.Length == 0 || lines[0].TrimEnd('\r') != "---")
        {
            return new WriteResult(false, $"Concept '{id}' is missing a YAML frontmatter block.", id);
        }

        var closingLine = -1;
        for (var i = 1; i < lines.Length; i++)
        {
            if (lines[i].TrimEnd('\r') == "---")
            {
                closingLine = i;
                break;
            }
        }

        if (closingLine < 0)
        {
            return new WriteResult(false, $"Concept '{id}' frontmatter block is not terminated with '---'.", id);
        }

        var frontmatterLines = lines[1..closingLine].ToList();

        var generatedLine = $"generated: {{ by: {actor}, at: {atUtc:yyyy-MM-ddTHH:mm:ssZ} }}";
        ReplaceOrAddLine(frontmatterLines, @"^generated:\s*\{", generatedLine);

        // A body change invalidates any prior human review — every agent
        // write lands back at draft; only a human promotes to stable.
        ReplaceOrAddLine(frontmatterLines, @"^status:\s*\S+", "status: draft");
        // The person who verified the old body didn't verify this one.
        RemoveKey(frontmatterLines, "verified");

        var newText = "---\n" + string.Join('\n', frontmatterLines) + "\n---\n\n" + newBody.TrimEnd('\n') + "\n";
        File.WriteAllText(path, newText);

        ConceptLog.Append(bundleRoot, $"**Update** — updated the body of `{id}` (by {actor}).", atUtc);
        return new WriteResult(true, $"Updated '{id}'.", id);
    }

    public static WriteResult AddLink(
        string bundleRoot,
        string fromId,
        string toId,
        string linkText,
        string section,
        string actor,
        DateTime atUtc) =>
        Recorded(bundleRoot, actor, atUtc, "link", _ => $"Link {fromId} to {toId}", null,
            () => AddLinkCore(bundleRoot, fromId, toId, linkText, section, actor, atUtc));

    private static WriteResult AddLinkCore(
        string bundleRoot,
        string fromId,
        string toId,
        string linkText,
        string section,
        string actor,
        DateTime atUtc)
    {
        var fromValidation = ValidateId(bundleRoot, fromId, out var fromPath);
        if (!fromValidation.Success)
        {
            return fromValidation;
        }

        if (!File.Exists(fromPath))
        {
            return new WriteResult(false, $"No concept with id '{fromId}'.", fromId);
        }

        var toValidation = ValidateId(bundleRoot, toId, out var toPath);
        if (!toValidation.Success)
        {
            return toValidation;
        }

        var rawText = File.ReadAllText(fromPath);
        var (_, body) = OkfParser.ParseConcept(rawText);

        var headingPattern = new Regex(
            $@"^#{{1,6}}\s+{Regex.Escape(section)}\s*$",
            RegexOptions.IgnoreCase | RegexOptions.Multiline);
        var linkLine = $"- [{linkText}](/{toId}.md)";

        var match = headingPattern.Match(body);
        string newBody;
        if (match.Success)
        {
            var lines = body.Split('\n').ToList();
            var headingLineIndex = body[..match.Index].Count(c => c == '\n');
            var insertAt = headingLineIndex + 1;
            while (insertAt < lines.Count && lines[insertAt].Trim().Length == 0)
            {
                insertAt++;
            }

            lines.Insert(insertAt, linkLine);

            // Keep a blank line between the inserted link and whatever
            // follows it, unless that's another list item (so several
            // links added under the same heading stack as one list).
            var nextIndex = insertAt + 1;
            if (nextIndex < lines.Count && lines[nextIndex].Trim().Length > 0 && !lines[nextIndex].TrimStart().StartsWith('-'))
            {
                lines.Insert(nextIndex, "");
            }

            newBody = string.Join('\n', lines);
        }
        else
        {
            newBody = body.TrimEnd('\n') + $"\n\n# {section}\n\n{linkLine}\n";
        }

        var updateResult = UpdateBodyCore(bundleRoot, fromId, newBody, actor, atUtc);
        if (!updateResult.Success)
        {
            return updateResult;
        }

        // Links may point at a concept that doesn't exist yet — SPEC.md §6.1
        // requires consumers to tolerate broken links rather than reject them.
        var note = File.Exists(toPath)
            ? ""
            : $" Note: '{toId}' does not currently exist in this bundle — the link is left dangling.";
        return new WriteResult(true, $"Linked '{fromId}' to '{toId}' under '# {section}'.{note}", fromId);
    }

    public static WriteResult FlagForReview(string bundleRoot, string id, string reason, string actor, DateTime atUtc) =>
        Recorded(bundleRoot, actor, atUtc, "flag", _ => $"Flag {id} for review", reason, () => FlagCore(bundleRoot, id, reason, actor, atUtc));

    private static WriteResult FlagCore(string bundleRoot, string id, string reason, string actor, DateTime atUtc)
    {
        var validation = ValidateId(bundleRoot, id, out var path);
        if (!validation.Success)
        {
            return validation;
        }

        if (!File.Exists(path))
        {
            return new WriteResult(false, $"No concept with id '{id}'.", id);
        }

        ConceptLog.Append(bundleRoot, $"**Flag** — `{id}` flagged for review by {actor}: {reason}", atUtc);
        return new WriteResult(true, $"Flagged '{id}' for review.", id);
    }

    public static WriteResult UpdateStatus(string bundleRoot, string id, string newStatus, string actor, DateTime atUtc)
    {
        var (action, verb) = newStatus.Trim().ToLowerInvariant() switch
        {
            "stable" => ("approve", "Approve"),
            "deprecated" => ("deprecate", "Deprecate"),
            _ => ("draft", "Return to draft:"),
        };
        return Recorded(bundleRoot, actor, atUtc, action, _ => $"{verb} {id}", null, () => UpdateStatusCore(bundleRoot, id, newStatus, actor, atUtc));
    }

    private static WriteResult UpdateStatusCore(string bundleRoot, string id, string newStatus, string actor, DateTime atUtc)
    {
        var validation = ValidateId(bundleRoot, id, out var path);
        if (!validation.Success)
        {
            return validation;
        }

        if (!File.Exists(path))
        {
            return new WriteResult(false, $"No concept with id '{id}'.", id);
        }

        // Validate status
        if (!ValidStatuses.Contains(newStatus.ToLower()))
        {
            return new WriteResult(false, $"Invalid status '{newStatus}'. Must be one of: {string.Join(", ", ValidStatuses)}.", id);
        }

        var rawText = File.ReadAllText(path);
        var lines = rawText.Split('\n');
        if (lines.Length == 0 || lines[0].TrimEnd('\r') != "---")
        {
            return new WriteResult(false, $"Concept '{id}' is missing a YAML frontmatter block.", id);
        }

        var closingLine = -1;
        for (var i = 1; i < lines.Length; i++)
        {
            if (lines[i].TrimEnd('\r') == "---")
            {
                closingLine = i;
                break;
            }
        }

        if (closingLine < 0)
        {
            return new WriteResult(false, $"Concept '{id}' frontmatter block is not terminated with '---'.", id);
        }

        var frontmatterLines = lines[1..closingLine].ToList();
        ReplaceOrAddLine(frontmatterLines, @"^status:\s*\S+", $"status: {newStatus.ToLower()}");

        // Add verified marker if promoting to stable
        if (newStatus.ToLower() == "stable")
        {
            AddVerification(frontmatterLines, $"{{ by: {actor}, at: {atUtc:yyyy-MM-ddTHH:mm:ssZ} }}");
        }

        var body = string.Join('\n', lines[(closingLine + 1)..]);
        var newText = "---\n" + string.Join('\n', frontmatterLines) + "\n---\n" + body;
        File.WriteAllText(path, newText);

        ConceptLog.Append(bundleRoot, $"**Status Update** — `{id}` status changed to {newStatus} by {actor}.", atUtc);
        return new WriteResult(true, $"Updated '{id}' status to {newStatus}.", id);
    }

    public static WriteResult Delete(string bundleRoot, string id, string actor, DateTime atUtc) =>
        Recorded(bundleRoot, actor, atUtc, "delete", _ => $"Delete {id}", null, () => DeleteCore(bundleRoot, id, actor, atUtc));

    /// <summary>
    /// Brings back a concept as it was in <paramref name="version"/>, as a new change: the history in between stays.
    /// The restored text is a draft until someone reviews it again, like any other edit.
    /// </summary>
    public static WriteResult Restore(string bundleRoot, string id, string version, string actor, DateTime atUtc)
    {
        var commit = version.TrimEnd('^');
        var shortVersion = (commit.Length > 7 ? commit[..7] : commit) + (version.EndsWith('^') ? "^" : "");
        return Recorded(bundleRoot, actor, atUtc, "restore", _ => $"Restore {id} to {shortVersion}", null, () =>
        {
            var validation = ValidateId(bundleRoot, id, out var path);
            if (!validation.Success)
            {
                return validation;
            }

            if (BundleHistory.Problem(bundleRoot) is { } problem)
            {
                return new WriteResult(false, problem, id);
            }

            if (BundleHistory.Read(bundleRoot, id, version) is not { } text)
            {
                return new WriteResult(false, $"'{id}' has no version {version}.", id);
            }

            var (frontmatter, body) = SplitFrontmatter(text.ReplaceLineEndings("\n"));
            if (frontmatter is null)
            {
                return new WriteResult(false, $"Version {version} of '{id}' has no frontmatter block.", id);
            }

            ReplaceOrAddLine(frontmatter, @"^generated:\s*\{", $"generated: {{ by: {actor}, at: {atUtc:yyyy-MM-ddTHH:mm:ssZ} }}");
            ReplaceOrAddLine(frontmatter, @"^status:\s*\S+", "status: draft");
            RemoveKey(frontmatter, "verified");

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "---\n" + string.Join('\n', frontmatter) + "\n---\n" + body);
            ConceptLog.Append(bundleRoot, $"**Restore** — restored `{id}` to the version from {shortVersion} (by {actor}).", atUtc);
            return new WriteResult(true, $"Restored '{id}' to {shortVersion} as a draft.", id);
        });
    }

    private static WriteResult DeleteCore(string bundleRoot, string id, string actor, DateTime atUtc)
    {
        var validation = ValidateId(bundleRoot, id, out var path);
        if (!validation.Success)
        {
            return validation;
        }

        if (!File.Exists(path))
        {
            return new WriteResult(false, $"No concept with id '{id}'.", id);
        }

        File.Delete(path);
        ConceptLog.Append(bundleRoot, $"**Deletion** — `{id}` deleted by {actor}.", atUtc);
        return new WriteResult(true, $"Deleted '{id}'.", id);
    }

    private static WriteResult Recorded(
        string bundleRoot, string actor, DateTime atUtc, string action, Func<string, string> summary, string? detail, Func<WriteResult> write) =>
        BundleHistory.Exclusive(bundleRoot, () =>
        {
            var result = write();
            if (!result.Success || result.ConceptId is not { } id || !BundleHistory.IsOn(bundleRoot))
            {
                return result;
            }

            var problem = BundleHistory.Record(bundleRoot, [id + ".md", "log.md"], actor, action, id, summary(id), detail, atUtc);
            return problem is null ? result : result with { Message = $"{result.Message} The change wasn't added to the bundle's history: {problem}" };
        });

    // The frontmatter lines and everything after the closing ---, or null lines when there's no block.
    private static (List<string>? Frontmatter, string Body) SplitFrontmatter(string text)
    {
        var lines = text.Split('\n');
        if (lines.Length == 0 || lines[0].TrimEnd('\r') != "---")
        {
            return (null, text);
        }

        for (var i = 1; i < lines.Length; i++)
        {
            if (lines[i].TrimEnd('\r') == "---")
            {
                return (lines[1..i].ToList(), string.Join('\n', lines[(i + 1)..]));
            }
        }

        return (null, text);
    }

    private static WriteResult ValidateId(string bundleRoot, string id, out string fullPath)
    {
        fullPath = "";

        if (string.IsNullOrWhiteSpace(id) || id.Contains("..") || id.Contains('\\') || id.StartsWith('/'))
        {
            return new WriteResult(false, $"'{id}' is not a valid concept id.");
        }

        var root = Path.GetFullPath(bundleRoot);
        var rootWithSeparator = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;
        var candidate = Path.GetFullPath(Path.Combine(root, id + ".md"));

        if (!candidate.StartsWith(rootWithSeparator, StringComparison.Ordinal))
        {
            return new WriteResult(false, $"'{id}' resolves outside the bundle.");
        }

        fullPath = candidate;
        return new WriteResult(true, "");
    }

    // OKF allows `verified` as one mapping or a list of them (SPEC.md §5.2); each approval is one more event.
    private static void AddVerification(List<string> lines, string entry)
    {
        var (start, end) = FindKey(lines, "verified");
        if (start < 0)
        {
            lines.Add($"verified: {entry}");
            return;
        }

        var inline = lines[start]["verified:".Length..].Trim();
        var block = new List<string> { "verified:" };
        if (inline.Length > 0)
        {
            block.Add($"  - {inline}");
        }

        block.AddRange(lines.Skip(start + 1).Take(end - start - 1));
        block.Add($"  - {entry}");
        lines.RemoveRange(start, end - start);
        lines.InsertRange(start, block);
    }

    private static void RemoveKey(List<string> lines, string key)
    {
        var (start, end) = FindKey(lines, key);
        if (start >= 0)
        {
            lines.RemoveRange(start, end - start);
        }
    }

    // A top-level key and the indented or list lines under it.
    private static (int Start, int End) FindKey(List<string> lines, string key)
    {
        var start = lines.FindIndex(l => Regex.IsMatch(l.TrimEnd('\r'), $@"^{Regex.Escape(key)}:(\s|$)"));
        if (start < 0)
        {
            return (-1, -1);
        }

        var end = start + 1;
        while (end < lines.Count && lines[end].Length > 0 && (lines[end][0] is ' ' or '\t' || lines[end].StartsWith("- ", StringComparison.Ordinal)))
        {
            end++;
        }

        return (start, end);
    }

    private static void ReplaceOrAddLine(List<string> lines, string pattern, string replacement)
    {
        var regex = new Regex(pattern);
        var index = lines.FindIndex(l => regex.IsMatch(l));
        if (index >= 0)
        {
            lines[index] = replacement;
        }
        else
        {
            lines.Add(replacement);
        }
    }

    private static string Slugify(string value)
    {
        var lowered = value.ToLowerInvariant();
        var slug = Regex.Replace(lowered, "[^a-z0-9]+", "-").Trim('-');
        return string.IsNullOrEmpty(slug) ? "item" : slug;
    }

    private static string Pluralize(string type)
    {
        var lower = type.ToLowerInvariant().Replace(' ', '-');
        return lower.EndsWith('s') ? lower : lower + "s";
    }

    private static string YamlString(string s)
    {
        var clean = Regex.Replace(s, @"\s+", " ").Trim();
        var escaped = clean.Replace("\\", "\\\\").Replace("\"", "\\\"");
        return $"\"{escaped}\"";
    }
}
