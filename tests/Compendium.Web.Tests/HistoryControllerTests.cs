using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Compendium.Web.Tests;

public class HistoryControllerTests : IDisposable
{
    private static readonly string Sample = Path.GetFullPath(Path.Combine(
        AppContext.BaseDirectory, "..", "..", "..", "..", "..", "catalog", "sample"));

    private const string Id = "systems/billing-service";

    private readonly string _bundleRoot = Directory.CreateTempSubdirectory("compendium-history-api-").FullName;
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _client;

    public HistoryControllerTests()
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
        TestGit.DeleteTree(_bundleRoot);
    }

    private static StringContent Json(string json) => new(json, Encoding.UTF8, "application/json");

    private async Task<JsonElement> Get(string url)
    {
        var response = await _client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
    }

    [Fact]
    public async Task WithoutHistoryTheApiSaysHowToTurnItOn()
    {
        var response = await _client.GetAsync($"/api/history/{Id}");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("History is off", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task AnEditShowsInTheConceptsHistoryWithItsChanges()
    {
        TestGit.KeepHistory(_bundleRoot);
        var put = await _client.PutAsync($"/api/concepts/{Id}/body", Json("""{"body":"# Billing\n\nNew text."}"""));
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);

        var history = await Get($"/api/history/{Id}");
        Assert.Equal(2, history.GetArrayLength());
        var edit = history[0];
        Assert.Equal("update", edit.GetProperty("action").GetString());
        Assert.Equal("process:compendium-api/0.1", edit.GetProperty("author").GetString());

        var version = await Get($"/api/history/{Id}?version={edit.GetProperty("version").GetString()}");
        Assert.Contains("New text.", version.GetProperty("text").GetString());
        Assert.Contains(version.GetProperty("changes").EnumerateArray(),
            l => l.GetProperty("kind").GetString() == "added" && l.GetProperty("text").GetString() == "New text.");
        Assert.Equal(0, version.GetProperty("comparedWithNow").GetArrayLength());
    }

    [Fact]
    public async Task RestoringAnEarlierVersionMakesItTheDraft()
    {
        TestGit.KeepHistory(_bundleRoot);
        var original = await File.ReadAllTextAsync(Path.Combine(_bundleRoot, Id + ".md"));
        await _client.PutAsync($"/api/concepts/{Id}/body", Json("""{"body":"Replaced."}"""));
        var first = (await Get($"/api/history/{Id}"))[1].GetProperty("version").GetString();

        var restore = await _client.PostAsync($"/api/history/{Id}", Json($$"""{"version":"{{first}}"}"""));

        Assert.Equal(HttpStatusCode.OK, restore.StatusCode);
        var concept = await Get($"/api/concepts/{Id}");
        Assert.Equal("draft", concept.GetProperty("status").GetString());
        Assert.Equal(OkfBody(original).ReplaceLineEndings("\n"), concept.GetProperty("body").GetString()!.Trim().ReplaceLineEndings("\n"));
        Assert.Equal("restore", (await Get($"/api/history/{Id}"))[0].GetProperty("action").GetString());
    }

    [Fact]
    public async Task ADeletedConceptIsListedWithTheVersionToRestore()
    {
        TestGit.KeepHistory(_bundleRoot);
        File.Delete(Path.Combine(_bundleRoot, Id + ".md"));
        TestGit.Run(_bundleRoot, "-c", "user.name=Ann", "-c", "user.email=ann@example.com", "-c", "commit.gpgsign=false", "commit", "-qam", "Remove billing");

        var deleted = (await Get("/api/history")).GetProperty("deleted");

        var item = Assert.Single(deleted.EnumerateArray());
        Assert.Equal((Id, "Ann"), (item.GetProperty("id").GetString(), item.GetProperty("deletedBy").GetString()));
        var restore = await _client.PostAsync($"/api/history/{Id}", Json($$"""{"version":"{{item.GetProperty("lastVersion").GetString()}}"}"""));
        Assert.Equal(HttpStatusCode.OK, restore.StatusCode);
        Assert.True(File.Exists(Path.Combine(_bundleRoot, Id + ".md")));
    }

    [Theory]
    [InlineData("HEAD")]
    [InlineData("--output=x")]
    [InlineData("0000000")]
    public async Task OnlyRealCommitIdsAreVersions(string version)
    {
        TestGit.KeepHistory(_bundleRoot);

        var get = await _client.GetAsync($"/api/history/{Id}?version={Uri.EscapeDataString(version)}");
        var restore = await _client.PostAsync($"/api/history/{Id}", Json($$"""{"version":"{{version}}"}"""));

        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, restore.StatusCode);
    }

    private static string OkfBody(string text) => Compendium.Okf.OkfParser.ParseConcept(text).Body.Trim();
}
