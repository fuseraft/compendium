namespace Compendium.Okf.Tests;

public class ConceptTrustTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    private static Concept Parse(string frontmatter)
    {
        var raw = $"---\ntitle: X\n{frontmatter}\n---\n\nBody\n";
        var (fm, body) = OkfParser.ParseConcept(raw);
        return new Concept { Id = "x", RawText = raw, Frontmatter = fm, Body = body };
    }

    [Fact]
    public void NoVerifiedIsUnverified() =>
        Assert.Equal(TrustTier.Unverified, ConceptTrust.Tier(Parse("status: stable")));

    [Fact]
    public void BareMappingCountsAsAOneElementList()
    {
        var concept = Parse("verified: { by: human:ahormati, at: 2026-06-25T09:00:00Z }");

        Assert.Equal(TrustTier.HumanReviewed, ConceptTrust.Tier(concept));
        Assert.Equal(new DateTimeOffset(2026, 6, 25, 9, 0, 0, TimeSpan.Zero), ConceptTrust.Verifications(concept).Single().At);
    }

    [Fact]
    public void ProcessesOnlyAreMachineConfirmed() =>
        Assert.Equal(TrustTier.MachineConfirmed, ConceptTrust.Tier(Parse("verified:\n  - { by: process:nightly, at: 2026-06-26T02:00:00Z }")));

    [Fact]
    public void AnyHumanInTheListIsHumanReviewed() =>
        Assert.Equal(TrustTier.HumanReviewed, ConceptTrust.Tier(Parse(
            "verified:\n  - { by: process:nightly, at: 2026-06-26T02:00:00Z }\n  - { by: human:jdoe, at: 2026-06-27T00:00:00Z }")));

    [Fact]
    public void AbsentStatusIsStable() => Assert.Equal("stable", Parse("type: System").Status);

    [Theory]
    [InlineData("2026-11-30T00:00:00Z", true)]
    [InlineData("2026-12-01T00:00:00Z", true)]
    [InlineData("2027-01-01T00:00:00Z", false)]
    [InlineData("not a date", false)]
    public void StaleOnOrAfterStaleAfter(string staleAfter, bool stale) =>
        Assert.Equal(stale, ConceptTrust.IsStale(Parse($"stale_after: {staleAfter}"), Now));

    [Fact]
    public void DescribeNamesStatusTierAndStaleness() =>
        Assert.Equal("draft, unverified, stale since 2026-11-30",
            ConceptTrust.Describe(Parse("status: draft\nstale_after: 2026-11-30T00:00:00Z"), Now));
}
