using System.Security.Claims;
using Compendium.Web.Services;
using Microsoft.Extensions.Configuration;

namespace Compendium.Web.Tests;

public class AuthSettingsTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("compendium-auth-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static AuthSettings Parse(Dictionary<string, string?> values) =>
        AuthSettings.FromConfiguration(new ConfigurationBuilder().AddInMemoryCollection(values).Build());

    private static Dictionary<string, string?> Saml(params (string Key, string? Value)[] extra)
    {
        var values = new Dictionary<string, string?>
        {
            ["Compendium:Auth:Mode"] = "saml",
            ["Compendium:Auth:Saml:IdpMetadata"] = "https://login.microsoftonline.us/tenant/federationmetadata/2007-06/federationmetadata.xml",
            ["Compendium:Auth:Saml:EntityId"] = "https://compendium.example.gov",
        };
        foreach (var (key, value) in extra)
        {
            values[key] = value;
        }

        return values;
    }

    [Fact]
    public void SignInIsOffByDefault()
    {
        var settings = Parse([]);

        Assert.Equal(AuthMode.None, settings.Mode);
        Assert.False(settings.SignInRequired);
        Assert.Equal(TimeSpan.FromHours(8), settings.Session);
    }

    [Fact]
    public void SamlReadsEntraClaimsByDefault()
    {
        var settings = Parse(Saml(("Compendium:Auth:Saml:PublicUrl", "https://compendium.example.gov/"), ("Compendium:Auth:Administrators:0", "admins")));

        Assert.Equal(AuthMode.Saml, settings.Mode);
        Assert.Equal("https://compendium.example.gov", settings.Saml!.PublicUrl);
        Assert.Contains("http://schemas.microsoft.com/ws/2008/06/identity/claims/groups", settings.Saml.MembershipClaims);
        Assert.Equal(["admins"], settings.Administrators);
    }

    [Theory]
    [InlineData("Compendium:Auth:Saml:IdpMetadata")]
    [InlineData("Compendium:Auth:Saml:EntityId")]
    public void SamlNeedsMetadataAndEntityId(string missing)
    {
        var values = Saml();
        values.Remove(missing);

        var error = Assert.Throws<InvalidOperationException>(() => Parse(values));

        Assert.Contains(missing, error.Message);
    }

    [Theory]
    [InlineData("Compendium:Auth:Mode", "Oidc")]
    [InlineData("Compendium:Auth:SessionHours", "0")]
    [InlineData("Compendium:Auth:SessionHours", "25")]
    [InlineData("Compendium:Auth:Saml:PublicUrl", "compendium.example.gov")]
    public void BadValuesAreRefused(string key, string value) =>
        Assert.Throws<InvalidOperationException>(() => Parse(Saml((key, value))));

    [Fact]
    public void RolesWithoutSignInAreRefused()
    {
        var catalog = new BundleCatalog(
            [new BundleEntry("hr", "HR", _dir, null) { Roles = new BundleRoles(["readers"], [], [], []) }], allowFolderAccess: false);

        var error = Assert.Throws<InvalidOperationException>(() => AuthSettings.Off.Validate(catalog, usesBundleList: true));

        Assert.Contains("sign-in is off", error.Message);
    }

    [Fact]
    public void SignInWithFolderAccessIsRefused()
    {
        var catalog = new BundleCatalog([new BundleEntry("hr", "HR", _dir, null)], allowFolderAccess: true);

        var error = Assert.Throws<InvalidOperationException>(() => Parse(Saml()).Validate(catalog, usesBundleList: true));

        Assert.Contains("AllowFolderAccess", error.Message);
    }

    [Fact]
    public void SignInWithTheSingleBundlePathIsRefused()
    {
        var catalog = new BundleCatalog([new BundleEntry("hr", "HR", _dir, null)], allowFolderAccess: false);

        var error = Assert.Throws<InvalidOperationException>(() => Parse(Saml()).Validate(catalog, usesBundleList: false));

        Assert.Contains("Compendium:Bundles", error.Message);
    }

    [Fact]
    public void RolesFollowTheHighestGroupAndIncludeTheOnesBelow()
    {
        var bundle = new BundleEntry("hr", "HR", _dir, null) { Roles = new BundleRoles(["r"], ["c"], ["v"], ["k"]) };
        var policy = new MembershipAccessPolicy(Parse(Saml(("Compendium:Auth:Administrators:0", "admins"))));

        Assert.Equal(BundleRole.Reader, policy.RoleIn(User("r"), bundle));
        Assert.Equal(BundleRole.Reviewer, policy.RoleIn(User("r", "v"), bundle));
        Assert.Equal(BundleRole.Curator, policy.RoleIn(User("k"), bundle));
        Assert.Null(policy.RoleIn(User("other"), bundle));
        Assert.Null(policy.RoleIn(new ClaimsPrincipal(new ClaimsIdentity([new Claim(AuthClaims.Member, "k")])), bundle));
        Assert.True(policy.Has(User("admins"), GlobalRole.Administrator));
        Assert.False(policy.Has(User("admins"), GlobalRole.Auditor));
    }

    [Theory]
    [InlineData("jdoe@agency.gov", "human:jdoe@agency.gov")]
    [InlineData("Jane Doe, x}", "human:Jane-Doe--x-")]
    public void ActorIsSafeInsideFrontmatter(string name, string expected)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, name)], "test"));

        Assert.Equal(expected, AuthClaims.Actor(user, "user:web-ui"));
        Assert.Equal("user:web-ui", AuthClaims.Actor(new ClaimsPrincipal(), "user:web-ui"));
    }

    private static ClaimsPrincipal User(params string[] memberships) =>
        new(new ClaimsIdentity(memberships.Select(m => new Claim(AuthClaims.Member, m)).Append(new Claim(ClaimTypes.Name, "u")), "test"));
}
