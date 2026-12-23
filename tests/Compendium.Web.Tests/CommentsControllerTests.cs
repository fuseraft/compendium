using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Compendium.Web.Tests;

public class CommentsControllerTests : IDisposable
{
    private static readonly string Sample = Path.GetFullPath(Path.Combine(
        AppContext.BaseDirectory, "..", "..", "..", "..", "..", "catalog", "sample"));

    private const string Id = "systems/billing-service";

    private readonly string _bundleRoot = Directory.CreateTempSubdirectory("compendium-comments-api-").FullName;
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _client;

    public CommentsControllerTests()
    {
        foreach (var file in Directory.GetFiles(Sample, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(_bundleRoot, Path.GetRelativePath(Sample, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }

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
        Directory.Delete(_bundleRoot, recursive: true);
    }

    private static StringContent Json(object value) => new(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json");

    private async Task<(HttpStatusCode Status, JsonElement Body)> Post(string url, object body)
    {
        var response = await _client.PostAsync(url, Json(body));
        return (response.StatusCode, JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement);
    }

    [Fact]
    public async Task ACorrectionIsProposedThenAcceptedAsAnEdit()
    {
        var original = await File.ReadAllTextAsync(Path.Combine(_bundleRoot, Id + ".md"));
        var (created, thread) = await Post($"/api/comments/{Id}", new
        {
            kind = "correction",
            text = "Card payments too.",
            quote = "collects payment via the payment",
            suggestion = "collects card and bank payments via the payment",
        });

        Assert.Equal(HttpStatusCode.Created, created);
        Assert.Equal(("correction", "open"), (thread.GetProperty("kind").GetString(), thread.GetProperty("state").GetString()));
        Assert.Equal(original, await File.ReadAllTextAsync(Path.Combine(_bundleRoot, Id + ".md")));

        var (accepted, closed) = await Post($"/api/comments/{Id}?thread={thread.GetProperty("id").GetString()}", new { action = "accept" });

        Assert.Equal(HttpStatusCode.OK, accepted);
        Assert.Equal("accepted", closed.GetProperty("state").GetString());
        var concept = JsonDocument.Parse(await _client.GetStringAsync($"/api/concepts/{Id}")).RootElement;
        Assert.Contains("collects card and bank payments", concept.GetProperty("body").GetString());
        Assert.Equal("draft", concept.GetProperty("status").GetString());
    }

    [Fact]
    public async Task OpenThreadsAreListedForTheBundleUntilClosed()
    {
        var (_, thread) = await Post($"/api/comments/{Id}", new { kind = "review-request", text = "Owner left." });
        await Post($"/api/comments/{Id}?thread={thread.GetProperty("id").GetString()}", new { action = "reply", text = "New owner is Ops." });

        var open = JsonDocument.Parse(await _client.GetStringAsync("/api/comments")).RootElement;
        Assert.Equal("New owner is Ops.", open[0].GetProperty("replies")[0].GetProperty("text").GetString());

        await Post($"/api/comments/{Id}?thread={thread.GetProperty("id").GetString()}", new { action = "close" });
        Assert.Equal(0, JsonDocument.Parse(await _client.GetStringAsync("/api/comments")).RootElement.GetArrayLength());
        Assert.Equal("resolved", JsonDocument.Parse(await _client.GetStringAsync($"/api/comments/{Id}")).RootElement[0].GetProperty("state").GetString());
    }

    [Fact]
    public async Task BadRequestsAreRefused()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await Post($"/api/comments/{Id}", new { kind = "shout", text = "x" })).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await Post("/api/comments/systems/nope", new { text = "x" })).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await Post($"/api/comments/{Id}?thread=c-000000000000", new { action = "reply", text = "x" })).Status);
        var (_, thread) = await Post($"/api/comments/{Id}", new { text = "Hello" });
        Assert.Equal(HttpStatusCode.BadRequest, (await Post($"/api/comments/{Id}?thread={thread.GetProperty("id").GetString()}", new { action = "accept" })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post($"/api/comments/{Id}?thread={thread.GetProperty("id").GetString()}", new { action = "delete" })).Status);
    }
}
