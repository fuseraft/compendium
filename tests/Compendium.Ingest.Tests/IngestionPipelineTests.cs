using Compendium.Okf;

namespace Compendium.Ingest.Tests;

public class IngestionPipelineTests
{
    [Fact]
    public void IngestsSupportedFilesAndSkipsUnsupportedOnes()
    {
        var sourceDir = CreateTempDir();
        var bundleDir = CreateTempDir();
        try
        {
            File.WriteAllText(Path.Combine(sourceDir, "notes.txt"), "Some notes.");
            File.WriteAllText(Path.Combine(sourceDir, "data.csv"), "Name,Owner\nWidget,Team A\nGadget,Team B");
            File.WriteAllText(Path.Combine(sourceDir, "unsupported.bin"), "binary-ish");

            var result = new IngestionPipeline().Ingest(sourceDir, bundleDir);

            Assert.Equal(2, result.FilesProcessed);
            Assert.Equal(3, result.ConceptsWritten); // 1 from notes.txt + 2 rows from data.csv
            Assert.Single(result.SkippedFiles);
            Assert.Empty(result.FailedFiles);

            Assert.True(File.Exists(Path.Combine(bundleDir, "references", "notes.txt")));
            Assert.True(File.Exists(Path.Combine(bundleDir, "references", "data.csv")));

            var bundle = BundleLoader.LoadBundle(bundleDir);
            Assert.Equal(3, bundle.Concepts.Count);

            var widget = bundle.Concepts.Values.Single(c => c.Title == "Widget");
            Assert.Equal("Document", widget.Type);
            Assert.Equal("draft", widget.Frontmatter["status"]);
        }
        finally
        {
            Directory.Delete(sourceDir, recursive: true);
            Directory.Delete(bundleDir, recursive: true);
        }
    }

    [Fact]
    public void ARunIsOneCommitOfTheFilesItWrote()
    {
        var sourceDir = CreateTempDir();
        var bundleDir = CreateTempDir();
        try
        {
            Directory.CreateDirectory(Path.Combine(bundleDir, ".compendium"));
            File.WriteAllText(Path.Combine(bundleDir, ".compendium", "config.json"), """{ "history": "git" }""");
            File.WriteAllText(Path.Combine(bundleDir, "mine.txt"), "not ingested");
            Git(bundleDir, "init", "-q");
            File.WriteAllText(Path.Combine(sourceDir, "notes.txt"), "Some notes.");
            File.WriteAllText(Path.Combine(sourceDir, "data.csv"), "Name,Owner\nWidget,Team A");

            var result = new IngestionPipeline().Ingest(sourceDir, bundleDir);

            Assert.Null(result.HistoryProblem);
            Assert.Equal("Ingest 2 file(s)", Git(bundleDir, "log", "--format=%s").Trim());
            Assert.Equal(
                ["documents/notes.md", "documents/widget.md", "log.md", "references/data.csv", "references/notes.txt"],
                Git(bundleDir, "show", "--name-only", "--format=", "HEAD").Split('\n', StringSplitOptions.RemoveEmptyEntries).Order());
            Assert.Equal("ingest", BundleHistory.Recent(bundleDir)[0].Action);
        }
        finally
        {
            DeleteTree(sourceDir);
            DeleteTree(bundleDir);
        }
    }

    /// <summary>Deletes a folder that may hold a git repository: git writes its objects read-only, which Windows won't delete.</summary>
    private static void DeleteTree(string path)
    {
        if (!Directory.Exists(path))
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(path, recursive: true);
    }

    private static string Git(string directory, params string[] arguments)
    {
        var start = new System.Diagnostics.ProcessStartInfo("git") { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = System.Diagnostics.Process.Start(start)!;
        var output = process.StandardOutput.ReadToEnd();
        process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
        return output;
    }

    [Fact]
    public void UsesTypeOptionForConceptFolderAndFrontmatter()
    {
        var sourceDir = CreateTempDir();
        var bundleDir = CreateTempDir();
        try
        {
            File.WriteAllText(Path.Combine(sourceDir, "report.txt"), "A report.");

            var result = new IngestionPipeline().Ingest(sourceDir, bundleDir, conceptType: "Report");

            Assert.Equal(1, result.ConceptsWritten);
            Assert.True(Directory.Exists(Path.Combine(bundleDir, "reports")));
        }
        finally
        {
            Directory.Delete(sourceDir, recursive: true);
            Directory.Delete(bundleDir, recursive: true);
        }
    }

    [Fact]
    public void ReingestRefreshesAnUnreviewedImport()
    {
        var sourceDir = CreateTempDir();
        var bundleDir = CreateTempDir();
        try
        {
            var source = Path.Combine(sourceDir, "runbook.txt");
            File.WriteAllText(source, "Old text.");
            new IngestionPipeline().Ingest(sourceDir, bundleDir);

            File.WriteAllText(source, "New text.");
            var result = new IngestionPipeline().Ingest(sourceDir, bundleDir);

            Assert.Equal(0, result.ConceptsCreated);
            Assert.Equal(1, result.ConceptsRefreshed);
            Assert.Empty(result.KeptConcepts);
            Assert.Contains("New text.", File.ReadAllText(Path.Combine(bundleDir, "documents", "runbook.md")));
        }
        finally
        {
            Directory.Delete(sourceDir, recursive: true);
            Directory.Delete(bundleDir, recursive: true);
        }
    }

    [Fact]
    public void ReingestKeepsAReviewedConceptAndItsReference()
    {
        var sourceDir = CreateTempDir();
        var bundleDir = CreateTempDir();
        try
        {
            var source = Path.Combine(sourceDir, "runbook.txt");
            File.WriteAllText(source, "Reviewed text.");
            new IngestionPipeline().Ingest(sourceDir, bundleDir);
            ConceptWriter.UpdateStatus(bundleDir, "documents/runbook", "stable", "user:web-ui", DateTime.UtcNow);
            var conceptPath = Path.Combine(bundleDir, "documents", "runbook.md");
            var reviewed = File.ReadAllText(conceptPath);

            File.WriteAllText(source, "Changed text.");
            var result = new IngestionPipeline().Ingest(sourceDir, bundleDir);

            Assert.Equal(["documents/runbook"], result.KeptConcepts);
            Assert.Equal(0, result.ConceptsWritten);
            Assert.Equal(reviewed, File.ReadAllText(conceptPath));
            Assert.Equal("Reviewed text.", File.ReadAllText(Path.Combine(bundleDir, "references", "runbook.txt")));
            Assert.Equal("Changed text.", File.ReadAllText(Path.Combine(bundleDir, "references", "runbook-2.txt")));
        }
        finally
        {
            Directory.Delete(sourceDir, recursive: true);
            Directory.Delete(bundleDir, recursive: true);
        }
    }

    [Fact]
    public void ReingestKeepsAConceptTheAgentWrote()
    {
        var sourceDir = CreateTempDir();
        var bundleDir = CreateTempDir();
        try
        {
            ConceptWriter.Create(bundleDir, "Document", "Runbook", "By the agent.", "# Overview\n\nAgent text.",
                null, "agent:compendium-agent/0.1", DateTime.UtcNow);
            File.WriteAllText(Path.Combine(sourceDir, "runbook.txt"), "Imported text.");

            var result = new IngestionPipeline().Ingest(sourceDir, bundleDir);

            Assert.Equal(["documents/runbook"], result.KeptConcepts);
            Assert.Contains("Agent text.", File.ReadAllText(Path.Combine(bundleDir, "documents", "runbook.md")));
        }
        finally
        {
            Directory.Delete(sourceDir, recursive: true);
            Directory.Delete(bundleDir, recursive: true);
        }
    }

    [Fact]
    public void IdenticalReingestReusesTheReference()
    {
        var sourceDir = CreateTempDir();
        var bundleDir = CreateTempDir();
        try
        {
            File.WriteAllText(Path.Combine(sourceDir, "runbook.txt"), "Same text.");
            new IngestionPipeline().Ingest(sourceDir, bundleDir);
            new IngestionPipeline().Ingest(sourceDir, bundleDir);

            Assert.Equal(["runbook.txt"], Directory.GetFiles(Path.Combine(bundleDir, "references")).Select(Path.GetFileName));
        }
        finally
        {
            Directory.Delete(sourceDir, recursive: true);
            Directory.Delete(bundleDir, recursive: true);
        }
    }

    [Fact]
    public void FilesInOneRunGetDistinctConcepts()
    {
        var sourceA = CreateTempDir();
        var sourceB = CreateTempDir();
        var bundleDir = CreateTempDir();
        try
        {
            var a = Path.Combine(sourceA, "notes.txt");
            var b = Path.Combine(sourceB, "notes.txt");
            File.WriteAllText(a, "First.");
            File.WriteAllText(b, "Second.");

            var result = new IngestionPipeline().Ingest([a, b], bundleDir);

            Assert.Equal(2, result.ConceptsCreated);
            Assert.Contains("First.", File.ReadAllText(Path.Combine(bundleDir, "documents", "notes.md")));
            Assert.Contains("Second.", File.ReadAllText(Path.Combine(bundleDir, "documents", "notes-2.md")));
        }
        finally
        {
            Directory.Delete(sourceA, recursive: true);
            Directory.Delete(sourceB, recursive: true);
            Directory.Delete(bundleDir, recursive: true);
        }
    }

    [Fact]
    public void IngestionIsLogged()
    {
        var sourceDir = CreateTempDir();
        var bundleDir = CreateTempDir();
        try
        {
            File.WriteAllText(Path.Combine(sourceDir, "runbook.txt"), "Text.");

            new IngestionPipeline().Ingest(sourceDir, bundleDir);

            var log = File.ReadAllText(Path.Combine(bundleDir, "log.md"));
            Assert.Contains("**Ingestion** — read 1 file(s): created 1 concept(s)", log);
            Assert.Contains("process:compendium-ingest/0.1", log);
        }
        finally
        {
            Directory.Delete(sourceDir, recursive: true);
            Directory.Delete(bundleDir, recursive: true);
        }
    }

    [Fact]
    public void IngestsNewDocumentAndImageTypes()
    {
        var sourceDir = CreateTempDir();
        var bundleDir = CreateTempDir();
        try
        {
            File.WriteAllText(Path.Combine(sourceDir, "page.html"), "<title>Runbook</title><p>Steps.</p>");
            File.WriteAllBytes(Path.Combine(sourceDir, "arch.png"), Extractors.ImageExtractorTests.Png(40, 30));

            var result = new IngestionPipeline().Ingest(sourceDir, bundleDir);

            Assert.Equal(2, result.ConceptsCreated);
            Assert.Empty(result.SkippedFiles);
            var image = File.ReadAllText(Path.Combine(bundleDir, "documents", "arch.md"));
            Assert.Contains("tags: [imported, image]", image);
            Assert.Contains("resource: /references/arch.png", image);
            Assert.Contains("width: \"40\"", image);
            Assert.True(File.Exists(Path.Combine(bundleDir, "documents", "runbook.md")));
        }
        finally
        {
            Directory.Delete(sourceDir, recursive: true);
            Directory.Delete(bundleDir, recursive: true);
        }
    }

    private static string CreateTempDir()
    {
        var path = Path.Combine(Path.GetTempPath(), "compendium-ingest-tests-" + Guid.NewGuid());
        Directory.CreateDirectory(path);
        return path;
    }
}
