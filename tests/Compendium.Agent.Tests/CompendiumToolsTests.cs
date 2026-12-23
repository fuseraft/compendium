using Compendium.Agent;
using Compendium.Okf;

namespace Compendium.Agent.Tests;

public class CompendiumToolsTests
{
    private static readonly string Sample = Path.Combine(
        AppContext.BaseDirectory, "..", "..", "..", "..", "..", "catalog", "sample");

    private static CompendiumTools LoadTools() => new(BundleLoader.LoadBundle(Sample));

    [Fact]
    public void ListConceptsFiltersByType()
    {
        var tools = LoadTools();

        var result = tools.ListConcepts("System");

        Assert.Contains("systems/billing-service", result);
        Assert.DoesNotContain("processes/order-fulfillment", result);
    }

    [Fact]
    public void ReadConceptReturnsRawText()
    {
        var tools = LoadTools();

        var result = tools.ReadConcept("systems/billing-service");

        Assert.Contains("type: System", result);
    }

    [Fact]
    public void ReadConceptMissingId()
    {
        var tools = LoadTools();

        var result = tools.ReadConcept("nope");

        Assert.Contains("No concept", result);
    }

    [Fact]
    public void SearchConceptsMatchesBodyText()
    {
        var tools = LoadTools();

        var result = tools.SearchConcepts("reservation");

        Assert.Contains("integrations/billing-to-inventory", result);
    }

    [Fact]
    public void SearchConceptsRanksAndShowsTrustAndTheMatchingLine()
    {
        var tools = LoadTools();

        var result = tools.SearchConcepts("payment settles", limit: 2);

        Assert.StartsWith("1. integrations/billing-to-inventory: Billing to Inventory", result);
        Assert.Contains("[stable, unverified]", result);
        Assert.Contains("Matched: payment, settles.", result);
        Assert.DoesNotContain("3. ", result);
    }

    [Fact]
    public void SearchConceptsSaysWhatToTryWhenNothingMatches() =>
        Assert.Contains("ReadIndex", LoadTools().SearchConcepts("zebra"));

    [Fact]
    public void ReadIndexStartsAtTheRootAndAnnotatesTrust()
    {
        var result = LoadTools().ReadIndex();

        Assert.Contains("index.md, written by a person", result);
        Assert.Contains("* [Billing Service](systems/billing-service.md) - Owns invoicing", result);
        Assert.Contains("[stable, unverified]", result);
    }

    [Fact]
    public void ReadIndexOpensAFolderAndRefusesOthers()
    {
        var tools = LoadTools();

        Assert.Contains("* [Inventory Service](inventory-service.md)", tools.ReadIndex("systems"));
        var miss = tools.ReadIndex("business-processes");
        Assert.Contains("No folder", miss);
        Assert.Contains("integrations, processes, systems", miss);
        Assert.Contains("No folder", tools.ReadIndex("../.."));
    }

    [Fact]
    public void ReadConceptShowsTrustAndLinksBothWays()
    {
        var result = LoadTools().ReadConcept("systems/inventory-service");

        Assert.Contains("Trust: stable, unverified", result);
        Assert.Contains("Linked from:\n- integrations/billing-to-inventory", result);
        Assert.Contains("- systems/billing-service: Billing Service", result);
        Assert.Contains("type: System", result);
    }

    [Fact]
    public void ReadConceptAcceptsAPathWithMdExtension() =>
        Assert.Contains("Trust:", LoadTools().ReadConcept("systems/billing-service.md"));

    [Fact]
    public void SourcesAreTheConceptsReadSinceTheLastReset()
    {
        var tools = LoadTools();
        tools.ReadConcept("systems/billing-service");
        tools.SearchConcepts("inventory");
        tools.ReadConcept("nope");
        tools.ReadConcept("processes/order-fulfillment");
        tools.ReadConcept("systems/billing-service");

        Assert.Equal(["systems/billing-service", "processes/order-fulfillment"], tools.SourcesRead);

        tools.ResetSources();
        Assert.Empty(tools.SourcesRead);
    }

    [Fact]
    public void ListConceptTypesReportsNoSpecWhenBundleHasNoConfig()
    {
        var tools = LoadTools();

        var result = tools.ListConceptTypes();

        Assert.Contains(".compendium/config.json", result);
    }
}

public class CompendiumToolsWriteTests : IDisposable
{
    private static readonly string Sample = Path.Combine(
        AppContext.BaseDirectory, "..", "..", "..", "..", "..", "catalog", "sample");

    private readonly string _bundleRoot;
    private readonly CompendiumTools _tools;

    public CompendiumToolsWriteTests()
    {
        _bundleRoot = Path.Combine(Path.GetTempPath(), "compendium-tools-tests-" + Guid.NewGuid());
        CopyDirectory(Sample, _bundleRoot);
        _tools = new CompendiumTools(BundleLoader.LoadBundle(_bundleRoot));
    }

    public void Dispose() => Directory.Delete(_bundleRoot, recursive: true);

    [Fact]
    public void CreatedConceptIsImmediatelyReadableInTheSameSession()
    {
        _tools.CreateConcept("System", "Notification Service", "Sends order status emails.", "# Overview\n\nSends emails.");

        var result = _tools.ReadConcept("systems/notification-service");

        Assert.Contains("status: draft", result);
        Assert.DoesNotContain("No concept", result);
    }

    [Fact]
    public void UpdatedBodyIsImmediatelyVisibleInTheSameSession()
    {
        _tools.UpdateConceptBody("systems/billing-service", "# Overview\n\nBrand new text.");

        var result = _tools.ReadConcept("systems/billing-service");

        Assert.Contains("Brand new text.", result);
    }

    [Fact]
    public void AddLinkIsImmediatelyVisibleInTheSameSession()
    {
        _tools.AddLink("systems/billing-service", "systems/inventory-service", "Inventory", "Integrations");

        var result = _tools.ReadConcept("systems/billing-service");

        Assert.Contains("- [Inventory](/systems/inventory-service.md)", result);
    }

    [Fact]
    public void FlagForReviewDoesNotChangeListConceptsOutput()
    {
        var before = _tools.ListConcepts();

        var message = _tools.FlagForReview("systems/billing-service", "Looks stale.");

        Assert.Contains("Flagged", message);
        Assert.Equal(before, _tools.ListConcepts());
    }

    [Fact]
    public void CreateConceptRejectsUnknownTypeWhenBundleConfigIsClosed()
    {
        WriteBundleConfig("""{ "types": { "System": { "directory": "systems" } }, "allow_new_types": "closed" }""");

        var result = _tools.CreateConcept("Widget", "Some Widget", "desc", "# Overview");

        Assert.Contains("not a recognized concept type", result);
        Assert.False(File.Exists(Path.Combine(_bundleRoot, "widgets", "some-widget.md")));
    }

    [Fact]
    public void CreateConceptSucceedsAndLogsProposalWhenTypeUnknownAndModeIsPropose()
    {
        WriteBundleConfig("""{ "types": { "System": { "directory": "systems" } }, "allow_new_types": "propose" }""");

        var result = _tools.CreateConcept("Widget", "Some Widget", "desc", "# Overview");

        Assert.Contains("Created", result);
        Assert.True(File.Exists(Path.Combine(_bundleRoot, "widgets", "some-widget.md")));

        var log = File.ReadAllText(Path.Combine(_bundleRoot, "log.md"));
        Assert.Contains("New type proposed", log);
    }

    [Fact]
    public void ListConceptTypesReturnsDeclaredTypesFromConfig()
    {
        WriteBundleConfig("""
            {
              "types": {
                "System": { "directory": "systems", "description": "An app or service." }
              },
              "allow_new_types": "propose"
            }
            """);

        var result = _tools.ListConceptTypes();

        Assert.Contains("System", result);
        Assert.Contains("An app or service.", result);
    }

    [Fact]
    public void ReadFileReadsInsideTheBundle()
    {
        var result = _tools.ReadFile("index.md");

        Assert.DoesNotContain("outside the directories", result);
        Assert.Contains("index.md", result);
    }

    [Fact]
    public void FileToolsDenyPathsOutsideTheBundle()
    {
        var outside = Path.Combine(Path.GetTempPath(), "compendium-outside-" + Guid.NewGuid());
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "notes.txt"), "private");
        try
        {
            Assert.Contains("outside the directories", _tools.ReadFile(Path.Combine(outside, "notes.txt")));
            Assert.Contains("outside the directories", _tools.ListFiles(outside));
            Assert.Contains("outside the directories", _tools.ReadDirectoryStructure(outside));
        }
        finally
        {
            Directory.Delete(outside, recursive: true);
        }
    }

    [Fact]
    public void FileToolsReadAnExtraRoot()
    {
        var repo = Path.Combine(Path.GetTempPath(), "compendium-repo-" + Guid.NewGuid());
        Directory.CreateDirectory(repo);
        File.WriteAllText(Path.Combine(repo, "Program.cs"), "class Program {}");
        try
        {
            var tools = new CompendiumTools(BundleLoader.LoadBundle(_bundleRoot), [repo]);

            Assert.Contains("class Program {}", tools.ReadFile(Path.Combine(repo, "Program.cs")));
            Assert.Contains("Program.cs", tools.ListFiles(repo));
        }
        finally
        {
            Directory.Delete(repo, recursive: true);
        }
    }

    private void WriteBundleConfig(string json)
    {
        var dir = Path.Combine(_bundleRoot, ".compendium");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "config.json"), json);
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
