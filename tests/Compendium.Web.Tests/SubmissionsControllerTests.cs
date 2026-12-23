using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Compendium.Web.Tests;

public class SubmissionsControllerTests : IDisposable
{
    private static readonly string Sample = Path.GetFullPath(Path.Combine(
        AppContext.BaseDirectory, "..", "..", "..", "..", "..", "catalog", "sample"));

    private readonly string _bundleRoot = Directory.CreateTempSubdirectory("compendium-submissions-api-").FullName;
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _client;

    public SubmissionsControllerTests()
    {
        foreach (var file in Directory.GetFiles(Sample, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(_bundleRoot, Path.GetRelativePath(Sample, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }

        Directory.CreateDirectory(Path.Combine(_bundleRoot, ".compendium", "forms"));
        File.WriteAllText(Path.Combine(_bundleRoot, ".compendium", "forms", "runbook.json"), """
            { "title": "Runbook", "type": "Runbook", "fields": [ { "name": "system", "required": true }, { "name": "steps", "kind": "textarea" } ],
              "template": "Steps for {{system}}:\n\n{{steps}}" }
            """);

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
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
        TestGit.DeleteTree(_bundleRoot);
    }

    private static StringContent Json(object value) => new(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json");

    private async Task<(HttpStatusCode Status, JsonElement Body)> Post(string url, object body)
    {
        var response = await _client.PostAsync(url, Json(body));
        return (response.StatusCode, JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement);
    }

    [Fact]
    public async Task ItemsAreDecidedOneByOneAndOnlyAcceptedOnesReachTheBundle()
    {
        var (created, submission) = await Post("/api/submissions", new
        {
            title = "Notes from the ops review",
            items = new[]
            {
                new { title = "Payroll", content = "Payroll runs on the 25th." },
                new { title = "Gossip", content = "Billing might move." },
            },
        });
        Assert.Equal(HttpStatusCode.Created, created);
        var id = submission.GetProperty("id").GetString();
        Assert.Equal("open", submission.GetProperty("state").GetString());

        var (accepted, afterAccept) = await Post($"/api/submissions/{id}", new
        {
            action = "decide", item = "i1", outcome = "new-concept", type = "Note", title = "Payroll run", description = "When pay goes out.",
        });
        var (rejected, afterReject) = await Post($"/api/submissions/{id}", new { action = "decide", item = "i2", outcome = "rejected", reason = "Not confirmed." });

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (accepted, rejected));
        Assert.Equal("open", afterAccept.GetProperty("state").GetString());
        Assert.Equal("closed", afterReject.GetProperty("state").GetString());
        var concept = afterReject.GetProperty("items")[0].GetProperty("decision").GetProperty("concept").GetString();
        var detail = JsonDocument.Parse(await _client.GetStringAsync($"/api/concepts/{concept}")).RootElement;
        Assert.Equal(("Payroll run", "stable"), (detail.GetProperty("title").GetString(), detail.GetProperty("status").GetString()));
        Assert.Equal("Not confirmed.", afterReject.GetProperty("items")[1].GetProperty("decision").GetProperty("reason").GetString());
        var search = await _client.GetStringAsync("/api/concepts/search?q=billing+might+move");
        Assert.DoesNotContain("Gossip", search);
    }

    [Fact]
    public async Task AFormsAnswersBecomeTheItem()
    {
        var (created, submission) = await Post("/api/submissions", new { form = "runbook", fields = new { system = "Billing", steps = "Restart it." } });

        Assert.Equal(HttpStatusCode.Created, created);
        Assert.Equal("Runbook: Billing", submission.GetProperty("title").GetString());
        Assert.Equal("Steps for Billing:\n\nRestart it.", submission.GetProperty("items")[0].GetProperty("content").GetString());
        Assert.Equal("runbook", submission.GetProperty("form").GetString());
    }

    [Fact]
    public async Task AFormsRulesAreChecked()
    {
        var (missing, error) = await Post("/api/submissions", new { form = "runbook", fields = new { steps = "Restart it." } });
        var (unknown, _) = await Post("/api/submissions", new { form = "nope", fields = new { } });

        Assert.Equal(HttpStatusCode.BadRequest, missing);
        Assert.Contains("system is required", error.GetProperty("error").GetString());
        Assert.Equal(HttpStatusCode.NotFound, unknown);
    }

    [Fact]
    public async Task BadRequestsAreRefused()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("/api/submissions", new { title = "Empty", items = Array.Empty<object>() })).Status);
        var (_, submission) = await Post("/api/submissions", new { title = "One", items = new[] { new { title = "A", content = "B" } } });
        var id = submission.GetProperty("id").GetString();
        Assert.Equal(HttpStatusCode.BadRequest, (await Post($"/api/submissions/{id}", new { action = "decide", item = "i1", outcome = "maybe" })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post($"/api/submissions/{id}", new { action = "decide", item = "i1", outcome = "rejected" })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post($"/api/submissions/{id}", new { action = "explode" })).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/api/submissions/s-000000000000")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/api/submissions/..%2F..%2Fetc")).StatusCode);
    }
}
