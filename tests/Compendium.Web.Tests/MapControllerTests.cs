using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Compendium.Web.Tests;

public class MapControllerTests : IDisposable
{
    private static readonly string Sample = Path.GetFullPath(Path.Combine(
        AppContext.BaseDirectory, "..", "..", "..", "..", "..", "catalog", "sample"));

    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _client;

    public MapControllerTests()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Compendium:BundlePath", Sample);
            builder.UseSetting("Urls", "http://127.0.0.1");
        });
        _client = _factory.CreateClient();
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    [Fact]
    public async Task TheSampleIntegrationIsOnTheMap()
    {
        var map = JsonDocument.Parse(await _client.GetStringAsync("/api/map")).RootElement;

        var edge = Assert.Single(map.GetProperty("edges").EnumerateArray());
        Assert.Equal(("systems/billing-service", "systems/inventory-service", "integrations/billing-to-inventory"),
            (edge.GetProperty("from").GetString(), edge.GetProperty("to").GetString(), edge.GetProperty("via").GetString()));
        Assert.Equal("ADR-014 Billing/Inventory decoupling", edge.GetProperty("evidence")[0].GetString());
        Assert.Equal(0, JsonDocument.Parse(await _client.GetStringAsync("/api/map?filter=nothing-like-this")).RootElement.GetProperty("edges").GetArrayLength());
    }

    [Fact]
    public async Task APathIsTheStepsDataTakes()
    {
        var paths = JsonDocument.Parse(await _client.GetStringAsync("/api/map/path?from=systems/billing-service&to=systems/inventory-service")).RootElement.GetProperty("paths");
        var back = JsonDocument.Parse(await _client.GetStringAsync("/api/map/path?from=systems/inventory-service&to=systems/billing-service")).RootElement.GetProperty("paths");

        Assert.Equal("integrations/billing-to-inventory", Assert.Single(Assert.Single(paths.EnumerateArray()).EnumerateArray()).GetProperty("via").GetString());
        Assert.Equal(0, back.GetArrayLength());
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/api/map/path?from=systems/billing-service&to=nowhere")).StatusCode);
    }
}
