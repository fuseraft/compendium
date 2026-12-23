using System.Text;
using Compendium.Ingest.Extractors;
using Compendium.Okf;

namespace Compendium.Ingest;

public sealed record IngestionResult(
    int FilesProcessed,
    int ConceptsWritten,
    IReadOnlyList<string> SkippedFiles,
    IReadOnlyList<(string File, string Error)> FailedFiles)
{
    public int ConceptsCreated { get; init; }

    public int ConceptsRefreshed { get; init; }

    /// <summary>Ids of existing concepts left alone because someone reviewed or wrote them.</summary>
    public IReadOnlyList<string> KeptConcepts { get; init; } = [];

    /// <summary>Why the run wasn't added to the bundle's git history, when it keeps one and that failed.</summary>
    public string? HistoryProblem { get; init; }
}

// Walks a file or directory, dispatches each file to the extractor for its
// extension, mirrors the original into <bundle>/references/ (SPEC.md §6.3),
// and writes one OKF concept per ExtractedRecord. One bad file never aborts
// the run — it's recorded in FailedFiles and ingestion continues.
//
// Re-ingesting refreshes concepts that are still unreviewed imports, and
// never touches one a person reviewed or that the agent, the API or a person
// wrote. Reference copies are never overwritten, so a kept concept's source
// stays the file it was reviewed against.
public sealed class IngestionPipeline
{
    // Extractors for archive-based formats (xlsx/docx/vsdx are zip; pdf has
    // its own compressed streams) fully materialize a file in memory with no
    // size cap of their own — this bounds exposure to a decompression-bomb
    // file pulled in from an untrusted connector source.
    private const long MaxFileSizeBytes = 200 * 1024 * 1024;

    private readonly Dictionary<string, (IDocumentExtractor Extractor, string Format)> ExtractorsByExtension;

    /// <summary>A pipeline that describes images with <paramref name="imageDescriber"/>, or only records their format and size without one.</summary>
    public IngestionPipeline(IImageDescriber? imageDescriber = null)
    {
        var images = new ImageExtractor(imageDescriber);
        ExtractorsByExtension = new(StringComparer.OrdinalIgnoreCase)
        {
            [".txt"] = (new TxtExtractor(), "txt"),
            [".md"] = (new MarkdownExtractor(), "markdown"),
            [".json"] = (new JsonExtractor(), "json"),
            [".xml"] = (new XmlExtractor(), "xml"),
            [".csv"] = (new SmartCsvExtractor(), "csv"),
            [".pdf"] = (new PdfExtractor(), "pdf"),
            [".docx"] = (new DocxExtractor(), "docx"),
            [".pptx"] = (new PptxExtractor(), "pptx"),
            [".html"] = (new HtmlExtractor(), "html"),
            [".htm"] = (new HtmlExtractor(), "html"),
            [".xlsx"] = (new SmartXlsxExtractor(), "xlsx"),
            [".eml"] = (new EmlExtractor(), "eml"),
            [".msg"] = (new MsgExtractor(), "msg"),
            [".ost"] = (new OstExtractor(), "ost"),
            [".drawio"] = (new DrawioExtractor(), "drawio"),
            [".vsdx"] = (new VsdxExtractor(), "vsdx"),
            [".archimate"] = (new ArchimateExtractor(), "archimate"),
            [".png"] = (images, "image"),
            [".jpg"] = (images, "image"),
            [".jpeg"] = (images, "image"),
            [".gif"] = (images, "image"),
            [".webp"] = (images, "image"),
        };
    }

    private const string Actor = "process:compendium-ingest/0.1";

    /// <summary>The records in one file, without writing anything; null when its format isn't supported.</summary>
    public IReadOnlyList<ExtractedRecord>? Extract(string file)
    {
        if (!ExtractorsByExtension.TryGetValue(Path.GetExtension(file), out var entry))
        {
            return null;
        }

        var size = new FileInfo(file).Length;
        if (size > MaxFileSizeBytes)
        {
            throw new InvalidOperationException($"The file is {size / (1024 * 1024)} MB, over the {MaxFileSizeBytes / (1024 * 1024)} MB limit.");
        }

        return entry.Extractor.Extract(file);
    }

    public IngestionResult Ingest(string sourcePath, string bundleRoot, string conceptType = "Document")
    {
        var files = File.Exists(sourcePath)
            ? new[] { sourcePath }
            : Directory.EnumerateFiles(sourcePath, "*", SearchOption.AllDirectories).ToArray();
        return Ingest(files, bundleRoot, conceptType);
    }

    /// <summary>Ingests several files as one run, so their concepts get distinct names.</summary>
    public IngestionResult Ingest(IReadOnlyList<string> files, string bundleRoot, string conceptType = "Document") =>
        BundleHistory.Exclusive(bundleRoot, () =>
        {
            var written = new List<string>();
            var result = IngestCore(files, bundleRoot, conceptType, written);
            if (written.Count == 0 || !BundleHistory.IsOn(bundleRoot))
            {
                return result;
            }

            var problem = BundleHistory.Record(
                bundleRoot, [.. written, "log.md"], Actor, "ingest", null, $"Ingest {result.FilesProcessed} file(s)", null, DateTime.UtcNow);
            return problem is null ? result : result with { HistoryProblem = problem };
        });

    private IngestionResult IngestCore(IReadOnlyList<string> files, string bundleRoot, string conceptType, List<string> written)
    {
        var referencesDir = Path.Combine(bundleRoot, "references");
        var typeDir = Pluralize(conceptType);
        var conceptsDir = Path.Combine(bundleRoot, typeDir);
        Directory.CreateDirectory(referencesDir);
        Directory.CreateDirectory(conceptsDir);

        var usedReferenceNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var usedConceptSlugs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var skipped = new List<string>();
        var failed = new List<(string, string)>();
        var kept = new List<string>();
        var processed = 0;
        var created = 0;
        var refreshed = 0;
        var atUtc = DateTime.UtcNow;

        foreach (var file in files)
        {
            var ext = Path.GetExtension(file);
            if (!ExtractorsByExtension.TryGetValue(ext, out var entry))
            {
                skipped.Add(file);
                continue;
            }

            processed++;

            var fileSize = new FileInfo(file).Length;
            if (fileSize > MaxFileSizeBytes)
            {
                failed.Add((file, $"File is {fileSize / (1024 * 1024)} MB, exceeding the {MaxFileSizeBytes / (1024 * 1024)} MB ingest limit"));
                continue;
            }

            try
            {
                var records = entry.Extractor.Extract(file);

                string? sharedMirrorName = null;
                if (records.Any(r => r.MirrorText is null))
                {
                    sharedMirrorName = Mirror(
                        referencesDir, Slug.Of(Path.GetFileNameWithoutExtension(file)), ext,
                        File.ReadAllBytes(file), usedReferenceNames);
                    written.Add($"references/{sharedMirrorName}");
                }

                foreach (var record in records)
                {
                    var slug = Slug.Unique(record.Title, usedConceptSlugs);
                    var conceptPath = Path.Combine(conceptsDir, $"{slug}.md");
                    var exists = File.Exists(conceptPath);
                    if (exists && !IsUnreviewedImport(conceptPath))
                    {
                        kept.Add($"{typeDir}/{slug}");
                        continue;
                    }

                    string resourcePath;
                    string sourceTitle;
                    if (record.MirrorText is not null)
                    {
                        var mirroredName = Mirror(
                            referencesDir, slug, ".txt", Encoding.UTF8.GetBytes(record.MirrorText), usedReferenceNames);
                        written.Add($"references/{mirroredName}");
                        resourcePath = $"/references/{mirroredName}";
                        sourceTitle = mirroredName;
                    }
                    else
                    {
                        resourcePath = $"/references/{sharedMirrorName}";
                        sourceTitle = Path.GetFileName(file);
                    }

                    var options = new ConceptOptions(
                        Type: conceptType,
                        Format: entry.Format,
                        SourceResourcePath: resourcePath,
                        SourceTitle: sourceTitle,
                        GeneratedAtUtc: atUtc);

                    File.WriteAllText(conceptPath, ConceptBuilder.Build(record, options));
                    written.Add($"{typeDir}/{slug}.md");
                    if (exists)
                    {
                        refreshed++;
                    }
                    else
                    {
                        created++;
                    }
                }
            }
            catch (Exception ex)
            {
                failed.Add((file, ex.Message));
            }
        }

        if (created + refreshed + kept.Count > 0)
        {
            ConceptLog.Append(bundleRoot, LogEntry(processed, created, refreshed, kept), atUtc);
        }

        return new IngestionResult(processed, created + refreshed, skipped, failed)
        {
            ConceptsCreated = created,
            ConceptsRefreshed = refreshed,
            KeptConcepts = kept,
        };
    }

    // Only a draft that ingestion itself wrote, and nobody verified, may be replaced.
    private static bool IsUnreviewedImport(string conceptPath)
    {
        try
        {
            var (frontmatter, _) = OkfParser.ParseConcept(File.ReadAllText(conceptPath));
            var status = frontmatter.TryGetValue("status", out var s) ? s?.ToString() : null;
            var by = frontmatter.TryGetValue("generated", out var g) && g is IDictionary<object, object> generated
                && generated.TryGetValue("by", out var b) ? b?.ToString() : null;
            return string.Equals(status, "draft", StringComparison.OrdinalIgnoreCase)
                && by is not null && by.StartsWith("process:compendium-ingest", StringComparison.Ordinal)
                && !frontmatter.ContainsKey("verified");
        }
        catch (Exception)
        {
            return false;
        }
    }

    // Reuses a reference with identical bytes; otherwise picks a free name rather than overwrite one.
    private static string Mirror(string referencesDir, string baseName, string ext, byte[] content, HashSet<string> used)
    {
        for (var i = 1; ; i++)
        {
            var name = (i == 1 ? baseName : $"{baseName}-{i}") + ext;
            if (used.Contains(name))
            {
                continue;
            }

            var path = Path.Combine(referencesDir, name);
            if (File.Exists(path))
            {
                if (!File.ReadAllBytes(path).AsSpan().SequenceEqual(content))
                {
                    continue;
                }
            }
            else
            {
                File.WriteAllBytes(path, content);
            }

            used.Add(name);
            return name;
        }
    }

    private static string LogEntry(int files, int created, int refreshed, IReadOnlyList<string> kept)
    {
        var entry = $"**Ingestion** — read {files} file(s): created {created} concept(s), refreshed {refreshed} unreviewed import(s)";
        if (kept.Count > 0)
        {
            var shown = string.Join(", ", kept.Take(10).Select(id => $"`{id}`"));
            var more = kept.Count > 10 ? $" and {kept.Count - 10} more" : "";
            entry += $", kept {kept.Count} reviewed or hand-written concept(s) unchanged: {shown}{more}";
        }

        return entry + $" (by {Actor}).";
    }

    private static string Pluralize(string type)
    {
        var lower = type.ToLowerInvariant().Replace(' ', '-');
        return lower.EndsWith('s') ? lower : lower + "s";
    }
}
