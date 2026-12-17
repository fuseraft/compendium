using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Compendium.Web.Tests;

public class StaticAssetsTests
{
    // Bootstrap once went missing (a dist/ ignore rule kept it out of git), and every page shipped unstyled.
    [Fact]
    public async Task EveryStylesheetThePageLinksIsServed()
    {
        using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder => builder.UseSetting("Urls", "http://127.0.0.1"));
        using var client = factory.CreateClient();

        var html = await client.GetStringAsync("/");
        var stylesheets = Regex.Matches(html, @"<link[^>]*rel=""stylesheet""[^>]*href=""(?<href>[^""]+)""")
            .Select(m => m.Groups["href"].Value)
            .Where(href => !href.StartsWith("http", StringComparison.Ordinal))
            .ToList();

        Assert.Contains(stylesheets, href => href.Contains("bootstrap"));
        foreach (var href in stylesheets)
        {
            var response = await client.GetAsync("/" + href.TrimStart('/'));
            Assert.True(response.StatusCode == HttpStatusCode.OK, $"{href} returned {(int)response.StatusCode}");
        }
    }
}
