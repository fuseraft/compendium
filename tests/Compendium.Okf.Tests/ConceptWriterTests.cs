namespace Compendium.Okf.Tests;

public class ConceptWriterTests : IDisposable
{
    private static readonly string Sample = Path.Combine(
        AppContext.BaseDirectory, "..", "..", "..", "..", "..", "catalog", "sample");

    private static readonly DateTime AtUtc = new(2026, 8, 16, 0, 0, 0, DateTimeKind.Utc);
    private const string Actor = "agent:compendium-agent/0.1";

    private readonly string _bundleRoot;

    public ConceptWriterTests()
    {
        _bundleRoot = Path.Combine(Path.GetTempPath(), "compendium-writer-tests-" + Guid.NewGuid());
        CopyDirectory(Sample, _bundleRoot);
    }

    public void Dispose() => Directory.Delete(_bundleRoot, recursive: true);

    [Fact]
    public void CreateWritesDraftFrontmatterAndLogsCreation()
    {
        var result = ConceptWriter.Create(
            _bundleRoot, "System", "Notification Service", "Sends order status emails.",
            "# Overview\n\nSends emails.", tags: null, Actor, AtUtc);

        Assert.True(result.Success);

        var path = Path.Combine(_bundleRoot, "systems", "notification-service.md");
        var text = File.ReadAllText(path);
        Assert.Contains("type: System", text);
        Assert.Contains("status: draft", text);
        Assert.Contains($"generated: {{ by: {Actor}, at: 2026-08-16T00:00:00Z }}", text);
        Assert.Contains("tags: [agent-authored]", text);

        var log = File.ReadAllText(Path.Combine(_bundleRoot, "log.md"));
        Assert.Contains("**Creation**", log);
        Assert.Contains("systems/notification-service", log);
    }

    [Fact]
    public void CreateDedupesOnIdCollision()
    {
        var result = ConceptWriter.Create(_bundleRoot, "System", "Billing Service", "Duplicate.", "# Overview", null, Actor, AtUtc);

        Assert.True(result.Success);
        Assert.Equal("systems/billing-service-2", result.ConceptId);
        var path = Path.Combine(_bundleRoot, "systems", "billing-service-2.md");
        Assert.True(File.Exists(path));
    }

    [Fact]
    public void CreateRejectsCollisionWhenDedupeDisabled()
    {
        var result = ConceptWriter.Create(
            _bundleRoot, "System", "Billing Service", "Duplicate.", "# Overview", null, Actor, AtUtc,
            dedupeOnCollision: false);

        Assert.False(result.Success);
        Assert.Equal("Concept already exists", result.Message);
        Assert.Equal("systems/billing-service", result.ConceptId);
        Assert.False(File.Exists(Path.Combine(_bundleRoot, "systems", "billing-service-2.md")));
    }

    [Fact]
    public void CreateHonorsExplicitStatusAndSkipsAgentTagWhenRequested()
    {
        var result = ConceptWriter.Create(
            _bundleRoot, "System", "Analytics API", "Real-time analytics.", "# Overview",
            tags: ["api"], Actor, AtUtc, status: "stable", addAgentAuthoredTag: false);

        Assert.True(result.Success);
        var text = File.ReadAllText(Path.Combine(_bundleRoot, "systems", "analytics-api.md"));
        Assert.Contains("status: stable", text);
        Assert.Contains("tags: [api]", text);
        Assert.DoesNotContain("agent-authored", text);
        Assert.Contains("verified:", text);
    }

    [Fact]
    public void CreateRejectsPathTraversalTitle()
    {
        var result = ConceptWriter.Create(
            _bundleRoot, "..", "../../evil", "desc", "body", null, Actor, AtUtc);

        Assert.False(result.Success);
    }

    [Fact]
    public void UpdateBodyPreservesOtherFrontmatterAndResetsStatus()
    {
        var result = ConceptWriter.UpdateBody(_bundleRoot, "systems/billing-service", "# Overview\n\nUpdated text.", Actor, AtUtc);

        Assert.True(result.Success);

        var text = File.ReadAllText(Path.Combine(_bundleRoot, "systems", "billing-service.md"));
        Assert.Contains("title: Billing Service", text);
        Assert.Contains("status: draft", text);
        Assert.Contains($"generated: {{ by: {Actor}, at: 2026-08-16T00:00:00Z }}", text);
        Assert.Contains("Updated text.", text);
    }

    [Fact]
    public void UpdateBodyDropsAnEarlierVerification()
    {
        ConceptWriter.UpdateStatus(_bundleRoot, "systems/billing-service", "stable", "user:web-ui", AtUtc);
        var path = Path.Combine(_bundleRoot, "systems", "billing-service.md");
        Assert.Contains("verified: { by: user:web-ui", File.ReadAllText(path));

        ConceptWriter.UpdateBody(_bundleRoot, "systems/billing-service", "# Overview\n\nRewritten.", Actor, AtUtc);

        var text = File.ReadAllText(path);
        Assert.Contains("status: draft", text);
        Assert.DoesNotContain("verified:", text);
    }

    [Fact]
    public void UpdateBodyDropsAVerificationList()
    {
        var path = Path.Combine(_bundleRoot, "systems", "billing-service.md");
        File.WriteAllText(path, File.ReadAllText(path).ReplaceLineEndings("\n").Replace("status: stable\n",
            "status: stable\nverified:\n  - { by: human:jdoe, at: 2026-06-25T09:00:00Z }\n  - { by: process:nightly, at: 2026-06-26T02:00:00Z }\n"));

        ConceptWriter.UpdateBody(_bundleRoot, "systems/billing-service", "# New", Actor, AtUtc);

        var text = File.ReadAllText(path);
        Assert.DoesNotContain("verified", text);
        Assert.DoesNotContain("human:jdoe", text);
        Assert.Equal(TrustTier.Unverified, ConceptTrust.Tier(BundleLoader.LoadBundle(_bundleRoot).Concepts["systems/billing-service"]));
    }

    [Fact]
    public void ApprovingAddsToTheVerificationsAlreadyThere()
    {
        var path = Path.Combine(_bundleRoot, "systems", "billing-service.md");
        File.WriteAllText(path, File.ReadAllText(path).ReplaceLineEndings("\n").Replace("status: stable\n",
            "status: draft\nverified: { by: process:nightly, at: 2026-06-26T02:00:00Z }\n"));

        ConceptWriter.UpdateStatus(_bundleRoot, "systems/billing-service", "stable", "human:jdoe", AtUtc);

        var concept = BundleLoader.LoadBundle(_bundleRoot).Concepts["systems/billing-service"];
        Assert.Equal(["process:nightly", "human:jdoe"], ConceptTrust.Verifications(concept).Select(v => v.By));
        Assert.Equal(TrustTier.HumanReviewed, ConceptTrust.Tier(concept));
    }

    [Fact]
    public void UpdateBodyMissingIdFails()
    {
        var result = ConceptWriter.UpdateBody(_bundleRoot, "systems/does-not-exist", "body", Actor, AtUtc);

        Assert.False(result.Success);
    }

    [Fact]
    public void AddLinkInsertsUnderExistingHeading()
    {
        var result = ConceptWriter.AddLink(
            _bundleRoot, "systems/billing-service", "systems/inventory-service", "Inventory", "Integrations", Actor, AtUtc);

        Assert.True(result.Success);

        var text = File.ReadAllText(Path.Combine(_bundleRoot, "systems", "billing-service.md"));
        Assert.Contains("- [Inventory](/systems/inventory-service.md)", text);
    }

    [Fact]
    public void AddLinkKeepsBlankLineBeforeFollowingProseParagraph()
    {
        // "Integrations" in the billing-service fixture is a heading
        // directly followed by a prose paragraph (no blank line list
        // items to sit alongside) — the inserted link must not run
        // straight into that paragraph's text.
        ConceptWriter.AddLink(
            _bundleRoot, "systems/billing-service", "systems/inventory-service", "Inventory", "Integrations", Actor, AtUtc);

        var text = File.ReadAllText(Path.Combine(_bundleRoot, "systems", "billing-service.md"));
        Assert.Contains("- [Inventory](/systems/inventory-service.md)\n\nOnce payment settles", text);
    }

    [Fact]
    public void AddLinkCreatesHeadingWhenAbsent()
    {
        var result = ConceptWriter.AddLink(
            _bundleRoot, "systems/billing-service", "systems/inventory-service", "Inventory", "Related Systems", Actor, AtUtc);

        Assert.True(result.Success);

        var text = File.ReadAllText(Path.Combine(_bundleRoot, "systems", "billing-service.md"));
        Assert.Contains("# Related Systems", text);
        Assert.Contains("- [Inventory](/systems/inventory-service.md)", text);
    }

    [Fact]
    public void AddLinkToleratesDanglingTarget()
    {
        var result = ConceptWriter.AddLink(
            _bundleRoot, "systems/billing-service", "systems/does-not-exist", "Nothing", "Integrations", Actor, AtUtc);

        Assert.True(result.Success);
        Assert.Contains("dangling", result.Message);
    }

    [Fact]
    public void FlagForReviewDoesNotModifyConceptFile()
    {
        var before = File.ReadAllText(Path.Combine(_bundleRoot, "systems", "billing-service.md"));

        var result = ConceptWriter.FlagForReview(_bundleRoot, "systems/billing-service", "Looks stale.", Actor, AtUtc);

        Assert.True(result.Success);
        var after = File.ReadAllText(Path.Combine(_bundleRoot, "systems", "billing-service.md"));
        Assert.Equal(before, after);

        var log = File.ReadAllText(Path.Combine(_bundleRoot, "log.md"));
        Assert.Contains("**Flag**", log);
        Assert.Contains("Looks stale.", log);
    }

    [Fact]
    public void LogAppendsNewestFirstAndGroupsBySameDay()
    {
        ConceptWriter.FlagForReview(_bundleRoot, "systems/billing-service", "First flag.", Actor, AtUtc);
        ConceptWriter.FlagForReview(_bundleRoot, "systems/inventory-service", "Second flag.", Actor, AtUtc);

        var log = File.ReadAllText(Path.Combine(_bundleRoot, "log.md"));
        var headingCount = log.Split('\n').Count(l => l.TrimEnd('\r') == "## 2026-08-16");
        Assert.Equal(1, headingCount);
        Assert.True(log.IndexOf("Second flag.", StringComparison.Ordinal) < log.IndexOf("First flag.", StringComparison.Ordinal));
    }

    [Fact]
    public void LogKeepsOneBlankLineAroundEachDay()
    {
        File.WriteAllText(Path.Combine(_bundleRoot, "log.md"), "# Log\n");

        ConceptWriter.FlagForReview(_bundleRoot, "systems/billing-service", "Older.", Actor, AtUtc);
        ConceptWriter.FlagForReview(_bundleRoot, "systems/billing-service", "Newer.", Actor, AtUtc.AddDays(1));

        var log = File.ReadAllText(Path.Combine(_bundleRoot, "log.md"));
        Assert.StartsWith("# Log\n\n## 2026-08-17\n\n- **Flag**", log);
        Assert.Contains("Newer.\n\n## 2026-08-16\n\n- **Flag**", log);
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var dir in Directory.GetDirectories(source, "*", SearchOption.AllDirectories))
        {
            Directory.CreateDirectory(Path.Combine(destination, Path.GetRelativePath(source, dir)));
        }

        foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            File.Copy(file, Path.Combine(destination, Path.GetRelativePath(source, file)));
        }
    }
}
