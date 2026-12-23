using System.Diagnostics;

namespace Compendium.Okf.Tests;

public class BundleHistoryTests : IDisposable
{
    private static readonly DateTime AtUtc = new(2026, 8, 16, 0, 0, 0, DateTimeKind.Utc);
    private const string Author = "human:jdoe@example.com";
    private const string Id = "systems/billing";

    private readonly TestBundle _bundle = new(
        (".compendium/config.json", """{ "history": "git" }"""),
        ("systems/billing.md", TestBundle.Concept("Billing", "Bills customers.", "Sends invoices.", "status: stable\nverified: { by: human:ann, at: 2026-01-01T00:00:00Z }\n")),
        ("systems/inventory.md", TestBundle.Concept("Inventory", "Tracks stock.", "Counts things.")));

    private readonly string _firstVersion;

    public BundleHistoryTests()
    {
        Git("init", "-q");
        Git("add", "-A");
        Git("-c", "user.name=Setup", "-c", "user.email=setup@example.com", "-c", "commit.gpgsign=false", "commit", "-q", "-m", "Start");
        _firstVersion = Git("rev-parse", "HEAD").Trim();
    }

    public void Dispose() => _bundle.Dispose();

    [Fact]
    public void EachChangeIsOneCommitByWhoeverMadeIt()
    {
        ConceptWriter.UpdateBody(_bundle.Root, Id, "Sends invoices monthly.", Author, AtUtc);

        var latest = BundleHistory.Log(_bundle.Root, Id)[0];
        Assert.Equal(Author, latest.Author);
        Assert.Equal("update", latest.Action);
        Assert.Equal($"Edit {Id}", latest.Summary);
        Assert.Equal(new DateTimeOffset(AtUtc), latest.At);
        Assert.Equal($"{Author} <jdoe@example.com>", Git("log", "-1", "--format=%an <%ae>").Trim());
        Assert.Equal(["log.md", $"{Id}.md"], Git("show", "--name-only", "--format=", "HEAD").Trim().Split('\n').Order());
    }

    [Fact]
    public void WhatSomeoneElseStagedStaysStagedAndUncommitted()
    {
        _bundle.Write("notes.txt", "my notes");
        Git("add", "notes.txt");

        ConceptWriter.FlagForReview(_bundle.Root, Id, "Prices changed.", Author, AtUtc);

        Assert.Contains("A  notes.txt", Git("status", "--porcelain"));
        Assert.DoesNotContain("notes.txt", Git("show", "--name-only", "--format=", "HEAD"));
    }

    [Fact]
    public void AFlagKeepsItsReasonAsTheChangesDetail()
    {
        ConceptWriter.FlagForReview(_bundle.Root, Id, "Prices changed.", Author, AtUtc);

        var latest = BundleHistory.Log(_bundle.Root, Id)[0];
        Assert.Equal("flag", latest.Action);
        Assert.Equal("Prices changed.", latest.Detail);
    }

    [Fact]
    public void ApprovingIsRecordedAsAnApproval()
    {
        ConceptWriter.UpdateBody(_bundle.Root, Id, "Sends invoices monthly.", Author, AtUtc);
        ConceptWriter.UpdateStatus(_bundle.Root, Id, "stable", "human:ann", AtUtc);

        var latest = BundleHistory.Log(_bundle.Root, Id)[0];
        Assert.Equal(("approve", $"Approve {Id}", "human:ann"), (latest.Action, latest.Summary, latest.Author));
    }

    [Fact]
    public void ACommitMadeOutsideCompendiumStillShows()
    {
        var log = BundleHistory.Log(_bundle.Root, Id);

        Assert.Equal(("Setup", "commit", "Start"), (log[^1].Author, log[^1].Action, log[^1].Summary));
    }

    [Fact]
    public void ChangesAndCompareShowTheLinesThatDiffer()
    {
        ConceptWriter.UpdateBody(_bundle.Root, Id, "Sends invoices monthly.", Author, AtUtc);
        var edit = BundleHistory.Log(_bundle.Root, Id)[0].Commit;

        var changes = BundleHistory.Changes(_bundle.Root, Id, edit);
        Assert.Contains(new DiffLine(DiffKind.Added, "Sends invoices monthly."), changes);
        Assert.Contains(new DiffLine(DiffKind.Removed, "Sends invoices."), changes);
        Assert.Equal(DiffKind.Hunk, changes[0].Kind);

        Assert.Equal(changes, BundleHistory.Compare(_bundle.Root, Id, _firstVersion));
        Assert.Empty(BundleHistory.Compare(_bundle.Root, Id, edit));
    }

    [Fact]
    public void RestoringBringsBackTheTextAsANewDraftAndKeepsWhatCameBetween()
    {
        ConceptWriter.UpdateBody(_bundle.Root, Id, "Sends invoices monthly.", Author, AtUtc);

        var result = ConceptWriter.Restore(_bundle.Root, Id, _firstVersion, "human:ann", AtUtc);

        Assert.True(result.Success, result.Message);
        var concept = _bundle.Load().Concepts[Id];
        Assert.Equal("Sends invoices.", concept.Body.Trim());
        Assert.Equal("draft", concept.Status);
        Assert.Equal(TrustTier.Unverified, ConceptTrust.Tier(concept));
        Assert.Equal(["restore", "update", "commit"], BundleHistory.Log(_bundle.Root, Id).Select(e => e.Action));
        Assert.Contains($"restored `{Id}` to the version from {_firstVersion[..7]}", _bundle.Read("log.md"));
    }

    [Fact]
    public void ADeletedConceptIsListedUntilItIsRestored()
    {
        ConceptWriter.Delete(_bundle.Root, Id, Author, AtUtc);

        var deleted = Assert.Single(BundleHistory.Deleted(_bundle.Root));
        Assert.Equal((Id, Author), (deleted.Id, deleted.Author));

        Assert.True(ConceptWriter.Restore(_bundle.Root, Id, deleted.LastVersion, Author, AtUtc).Success);
        Assert.Equal($"Restore {Id} to {deleted.Commit[..7]}^", BundleHistory.Log(_bundle.Root, Id)[0].Summary);
        Assert.Equal("Billing", _bundle.Load().Concepts[Id].Title);
        Assert.Empty(BundleHistory.Deleted(_bundle.Root));
    }

    [Fact]
    public void RecentListsChangesAcrossTheBundle()
    {
        ConceptWriter.UpdateBody(_bundle.Root, "systems/inventory", "Counts more things.", Author, AtUtc);
        ConceptWriter.FlagForReview(_bundle.Root, Id, "Check it.", Author, AtUtc);

        Assert.Equal(["flag", "update", "commit"], BundleHistory.Recent(_bundle.Root).Select(e => e.Action));
    }

    [Fact]
    public void RestoringAVersionThatNeverHadTheConceptFails()
    {
        var result = ConceptWriter.Restore(_bundle.Root, "systems/nothing", _firstVersion, Author, AtUtc);

        Assert.False(result.Success);
        Assert.Contains("has no version", result.Message);
    }

    [Theory]
    [InlineData("HEAD")]
    [InlineData("--output=/tmp/x")]
    [InlineData("abc12")]
    [InlineData("abc1234:../secret")]
    [InlineData(null)]
    public void OnlyCommitIdsAreAcceptedAsVersions(string? version)
    {
        Assert.False(BundleHistory.IsVersion(version));
        Assert.Null(BundleHistory.Read(_bundle.Root, Id, version ?? ""));
    }

    [Fact]
    public void WithHistoryOffNothingIsCommitted()
    {
        _bundle.Write(".compendium/config.json", "{}");
        Git("-c", "user.name=Setup", "-c", "user.email=setup@example.com", "-c", "commit.gpgsign=false", "commit", "-qam", "Off");

        var result = ConceptWriter.UpdateBody(_bundle.Root, Id, "Sends invoices monthly.", Author, AtUtc);

        Assert.Equal($"Updated '{Id}'.", result.Message);
        Assert.Equal("Off", Git("log", "-1", "--format=%s").Trim());
        Assert.Contains("History is off", BundleHistory.Problem(_bundle.Root));
    }

    [Fact]
    public void WithHistoryOnOutsideARepositoryTheChangeIsMadeAndTheProblemSaid()
    {
        using var bundle = new TestBundle(
            (".compendium/config.json", """{ "history": "git" }"""),
            ("systems/billing.md", TestBundle.Concept("Billing")));
        if (BundleHistory.Problem(bundle.Root)?.Contains("isn't in a git repository") != true)
        {
            return; // The temp folder is itself inside a repository on this machine.
        }

        var result = ConceptWriter.UpdateBody(bundle.Root, Id, "New body.", Author, AtUtc);

        Assert.True(result.Success);
        Assert.Contains("isn't in a git repository", result.Message);
        Assert.Equal("New body.", bundle.Load().Concepts[Id].Body.Trim());
    }

    private string Git(params string[] arguments)
    {
        var start = new ProcessStartInfo("git") { WorkingDirectory = _bundle.Root, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, $"git {string.Join(' ', arguments)}: {error}");
        return output;
    }
}
