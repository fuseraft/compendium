using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Compendium.Web.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Compendium.Web.Tests;

public class ConceptsControllerTests : IDisposable
{
    private static readonly string Sample = Path.GetFullPath(Path.Combine(
        AppContext.BaseDirectory, "..", "..", "..", "..", "..", "catalog", "sample"));

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    private readonly string _bundleRoot;
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _client;

    public ConceptsControllerTests()
    {
        _bundleRoot = Path.Combine(Path.GetTempPath(), "compendium-web-api-tests-" + Guid.NewGuid());
        CopyDirectory(Sample, _bundleRoot);

        _factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseSetting("Compendium:BundlePath", _bundleRoot);
                builder.UseSetting("Urls", "http://127.0.0.1");
            });

        _client = _factory.CreateClient();
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
        try
        {
            Directory.Delete(_bundleRoot, recursive: true);
        }
        catch
        {
            // best effort cleanup
        }
    }

    [Fact]
    public async Task ListConcepts_ReturnsStructuredArray()
    {
        var response = await _client.GetAsync("/api/concepts");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(JsonValueKind.Array, doc.RootElement.ValueKind);

        var billing = doc.RootElement.EnumerateArray()
            .First(e => e.GetProperty("id").GetString() == "systems/billing-service");

        Assert.Equal("System", billing.GetProperty("type").GetString());
        Assert.Equal("Billing Service", billing.GetProperty("title").GetString());
        Assert.Equal("stable", billing.GetProperty("status").GetString());
        Assert.Contains(billing.GetProperty("tags").EnumerateArray().Select(t => t.GetString()), t => t == "billing");
        Assert.Equal("human:compendium-team", billing.GetProperty("generated").GetProperty("by").GetString());
    }

    [Fact]
    public async Task ListConcepts_FiltersByTypeTagStatusAndPaginates()
    {
        var systems = await _client.GetFromJsonAsync<JsonElement[]>("/api/concepts?type=System", JsonOptions);
        Assert.NotNull(systems);
        Assert.All(systems!, c => Assert.Equal("System", c.GetProperty("type").GetString()));

        var tagged = await _client.GetFromJsonAsync<JsonElement[]>("/api/concepts?tag=finance", JsonOptions);
        Assert.NotNull(tagged);
        Assert.Contains(tagged!, c => c.GetProperty("id").GetString() == "systems/billing-service");

        var stable = await _client.GetFromJsonAsync<JsonElement[]>("/api/concepts?status=stable", JsonOptions);
        Assert.NotNull(stable);
        Assert.All(stable!, c => Assert.Equal("stable", c.GetProperty("status").GetString()));

        var page = await _client.GetFromJsonAsync<JsonElement[]>("/api/concepts?limit=1&offset=0", JsonOptions);
        Assert.NotNull(page);
        Assert.Single(page!);
    }

    [Fact]
    public async Task GetConcept_ReturnsStructuredDetail_ForMultiSegmentId()
    {
        var response = await _client.GetAsync("/api/concepts/systems/billing-service");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;

        Assert.Equal("systems/billing-service", root.GetProperty("id").GetString());
        Assert.Equal("System", root.GetProperty("type").GetString());
        Assert.Equal("Billing Service", root.GetProperty("title").GetString());
        Assert.Contains("Billing Service issues invoices", root.GetProperty("body").GetString());
        Assert.True(root.GetProperty("frontmatter").TryGetProperty("type", out _));
        Assert.True(root.TryGetProperty("links", out var links));
        Assert.True(links.GetArrayLength() >= 1);
    }

    [Fact]
    public async Task GetConcept_Missing_Returns404WithErrorShape()
    {
        var response = await _client.GetAsync("/api/concepts/systems/does-not-exist");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Concept not found", doc.RootElement.GetProperty("error").GetString());
        Assert.Equal("systems/does-not-exist", doc.RootElement.GetProperty("id").GetString());
    }

    [Fact]
    public async Task SearchConcepts_UsesQParam_AndReturnsSnippets()
    {
        var response = await _client.GetAsync("/api/concepts/search?q=reservation&limit=5");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;

        Assert.Equal("reservation", root.GetProperty("query").GetString());
        Assert.True(root.GetProperty("count").GetInt32() >= 1);

        var results = root.GetProperty("results");
        Assert.True(results.GetArrayLength() >= 1);

        var first = results[0];
        Assert.False(string.IsNullOrWhiteSpace(first.GetProperty("id").GetString()));
        Assert.Contains("reservation", first.GetProperty("snippet").GetString()!, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("<mark>", first.GetProperty("snippet").GetString()!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SearchConcepts_RanksAndReportsTrust()
    {
        using var doc = JsonDocument.Parse(await _client.GetStringAsync("/api/concepts/search?q=payment%20settles"));
        var results = doc.RootElement.GetProperty("results");

        Assert.Equal("integrations/billing-to-inventory", results[0].GetProperty("id").GetString());
        Assert.Equal("stable", results[0].GetProperty("status").GetString());
        Assert.Equal("unverified", results[0].GetProperty("trust").GetString());
        Assert.False(results[0].GetProperty("stale").GetBoolean());
        Assert.True(results[0].GetProperty("score").GetDouble() >= results[1].GetProperty("score").GetDouble());
    }

    [Fact]
    public async Task SearchConcepts_SnippetEncodesConceptText()
    {
        File.WriteAllText(Path.Combine(_bundleRoot, "systems", "evil.md"),
            "---\ntype: System\ntitle: Evil\ndescription: x\n---\n\nThe widget <script>alert(1)</script> lives here.\n");

        using var doc = JsonDocument.Parse(await _client.GetStringAsync("/api/concepts/search?q=widget"));
        var snippet = doc.RootElement.GetProperty("results")[0].GetProperty("snippet").GetString()!;

        Assert.Contains("<mark>widget</mark>", snippet);
        Assert.Contains("&lt;script&gt;", snippet);
        Assert.DoesNotContain("<script>", snippet);
    }

    [Fact]
    public async Task GetConcept_ListsLinkedFromAndTrust()
    {
        using var doc = JsonDocument.Parse(await _client.GetStringAsync("/api/concepts/systems/inventory-service"));
        var root = doc.RootElement;

        Assert.Contains(root.GetProperty("linkedFrom").EnumerateArray(), l => l.GetProperty("id").GetString() == "integrations/billing-to-inventory");
        Assert.Equal("unverified", root.GetProperty("trust").GetString());
    }

    [Fact]
    public async Task SearchConcepts_MissingQ_Returns400()
    {
        var response = await _client.GetAsync("/api/concepts/search");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Contains("q", doc.RootElement.GetProperty("error").GetString()!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CreateConcept_Returns201WithIdAndMessage()
    {
        var payload = new
        {
            type = "System",
            title = "Analytics API",
            body = "# Overview\n\nReal-time analytics service.",
            tags = new[] { "api", "analytics" },
        };

        var response = await _client.PostAsJsonAsync("/api/concepts", payload);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("systems/analytics-api", doc.RootElement.GetProperty("id").GetString());
        Assert.Equal("Concept created successfully", doc.RootElement.GetProperty("message").GetString());

        Assert.True(File.Exists(Path.Combine(_bundleRoot, "systems", "analytics-api.md")));
        var text = await File.ReadAllTextAsync(Path.Combine(_bundleRoot, "systems", "analytics-api.md"));
        Assert.Contains("status: draft", text);
        Assert.DoesNotContain("agent-authored", text);
        Assert.Contains("Real-time analytics service.", text);
    }

    [Fact]
    public async Task CreateConcept_OmittingDescription_AutoGeneratesFromBody()
    {
        var payload = new
        {
            type = "System",
            title = "Metrics Collector",
            body = "# Overview\n\nCollects runtime metrics from services.",
        };

        var response = await _client.PostAsJsonAsync("/api/concepts", payload);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var text = await File.ReadAllTextAsync(Path.Combine(_bundleRoot, "systems", "metrics-collector.md"));
        Assert.Contains("description:", text);
        Assert.Contains("Collects runtime metrics", text);
    }

    [Fact]
    public async Task CreateConcept_AcceptsOptionalStatus()
    {
        var payload = new
        {
            type = "System",
            title = "Stable Service",
            body = "# Overview\n\nAlready reviewed.",
            status = "stable",
        };

        var response = await _client.PostAsJsonAsync("/api/concepts", payload);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var text = await File.ReadAllTextAsync(Path.Combine(_bundleRoot, "systems", "stable-service.md"));
        Assert.Contains("status: stable", text);
        Assert.Contains("verified:", text);
    }

    [Fact]
    public async Task CreateConcept_Collision_Returns409()
    {
        var payload = new
        {
            type = "System",
            title = "Billing Service",
            body = "# Overview\n\nDuplicate.",
        };

        var response = await _client.PostAsJsonAsync("/api/concepts", payload);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Concept already exists", doc.RootElement.GetProperty("error").GetString());
        Assert.Equal("systems/billing-service", doc.RootElement.GetProperty("id").GetString());
        Assert.False(File.Exists(Path.Combine(_bundleRoot, "systems", "billing-service-2.md")));
    }

    [Fact]
    public async Task CreateConcept_MissingTitle_Returns400()
    {
        var payload = new
        {
            type = "System",
            body = "# Overview\n\nNo title.",
        };

        var response = await _client.PostAsJsonAsync("/api/concepts", payload);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Contains("title", doc.RootElement.GetProperty("error").GetString()!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task UpdateBody_Succeeds_AndMissingReturns404()
    {
        var ok = await _client.PutAsJsonAsync(
            "/api/concepts/systems/billing-service/body",
            new { body = "# Overview\n\nUpdated via API." });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);

        using (var doc = JsonDocument.Parse(await ok.Content.ReadAsStringAsync()))
        {
            Assert.Equal("Concept body updated successfully", doc.RootElement.GetProperty("message").GetString());
        }

        var text = await File.ReadAllTextAsync(Path.Combine(_bundleRoot, "systems", "billing-service.md"));
        Assert.Contains("Updated via API.", text);

        var missing = await _client.PutAsJsonAsync(
            "/api/concepts/systems/does-not-exist/body",
            new { body = "# Overview" });
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);

        using var err = JsonDocument.Parse(await missing.Content.ReadAsStringAsync());
        Assert.Equal("Concept not found", err.RootElement.GetProperty("error").GetString());
        Assert.Equal("systems/does-not-exist", err.RootElement.GetProperty("id").GetString());
    }

    [Fact]
    public async Task AddLink_Succeeds_ForMultiSegmentId()
    {
        var response = await _client.PostAsJsonAsync(
            "/api/concepts/systems/billing-service/links",
            new
            {
                toId = "systems/inventory-service",
                linkText = "Inventory",
                section = "Integrations",
            });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Link added successfully", doc.RootElement.GetProperty("message").GetString());

        var text = await File.ReadAllTextAsync(Path.Combine(_bundleRoot, "systems", "billing-service.md"));
        Assert.Contains("- [Inventory](/systems/inventory-service.md)", text);
    }

    [Fact]
    public async Task FlagForReview_Succeeds_AndMissingReturns404()
    {
        var ok = await _client.PostAsJsonAsync(
            "/api/concepts/systems/billing-service/flag",
            new { reason = "Looks stale" });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);

        using (var doc = JsonDocument.Parse(await ok.Content.ReadAsStringAsync()))
        {
            Assert.Equal("Concept flagged for review", doc.RootElement.GetProperty("message").GetString());
        }

        var log = await File.ReadAllTextAsync(Path.Combine(_bundleRoot, "log.md"));
        Assert.Contains("Looks stale", log);

        var missing = await _client.PostAsJsonAsync(
            "/api/concepts/systems/does-not-exist/flag",
            new { reason = "gone" });
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task NoBundleLoaded_Returns400ErrorObject()
    {
        await using var emptyFactory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseSetting("Compendium:BundlePath", "");
            });

        using var client = emptyFactory.CreateClient();
        var response = await client.GetAsync("/api/concepts");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("No bundle loaded", doc.RootElement.GetProperty("error").GetString());
        Assert.True(doc.RootElement.TryGetProperty("details", out _));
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
