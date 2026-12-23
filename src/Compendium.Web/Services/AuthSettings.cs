using System.Security.Claims;
using System.Text.RegularExpressions;

namespace Compendium.Web.Services;

public enum AuthMode
{
    /// <summary>No sign-in: a single-user local server.</summary>
    None,

    /// <summary>Sign-in through a SAML 2.0 identity provider such as Microsoft Entra ID.</summary>
    Saml,
}

/// <summary>Where the identity provider is and which of its claims Compendium reads.</summary>
public sealed record SamlSettings(
    string IdpMetadata,
    string EntityId,
    string? PublicUrl,
    IReadOnlyList<string> NameClaims,
    IReadOnlyList<string> MembershipClaims);

/// <summary>The server's <c>Compendium:Auth</c> settings.</summary>
public sealed record AuthSettings(
    AuthMode Mode,
    SamlSettings? Saml,
    TimeSpan Session,
    IReadOnlyList<string> Administrators,
    IReadOnlyList<string> Auditors)
{
    public static readonly AuthSettings Off = new(AuthMode.None, null, TimeSpan.FromHours(8), [], []);

    // Entra ID's claim names; another identity provider can be pointed at its own.
    private static readonly string[] DefaultNameClaims =
    [
        "http://schemas.xmlsoap.org/ws/2005/05/identity/claims/name",
        ClaimTypes.NameIdentifier,
    ];

    private static readonly string[] DefaultMembershipClaims =
    [
        "http://schemas.microsoft.com/ws/2008/06/identity/claims/groups",
        "http://schemas.microsoft.com/ws/2008/06/identity/claims/role",
    ];

    public bool SignInRequired => Mode != AuthMode.None;

    public static AuthSettings FromConfiguration(IConfiguration config)
    {
        var section = config.GetSection("Compendium:Auth");
        var modeText = section["Mode"];
        if (!Enum.TryParse<AuthMode>(string.IsNullOrWhiteSpace(modeText) ? "None" : modeText, ignoreCase: true, out var mode))
        {
            throw new InvalidOperationException($"Compendium:Auth:Mode '{modeText}' isn't known. Use None or Saml.");
        }

        var hours = section.GetValue("SessionHours", 8.0);
        if (hours is <= 0 or > 24)
        {
            throw new InvalidOperationException("Compendium:Auth:SessionHours must be more than 0 and at most 24.");
        }

        SamlSettings? saml = null;
        if (mode == AuthMode.Saml)
        {
            var samlSection = section.GetSection("Saml");
            saml = new SamlSettings(
                Required(samlSection, "IdpMetadata"),
                Required(samlSection, "EntityId"),
                PublicUrl(samlSection["PublicUrl"]),
                List(samlSection, "NameClaims") is { Count: > 0 } names ? names : DefaultNameClaims,
                List(samlSection, "MembershipClaims") is { Count: > 0 } claims ? claims : DefaultMembershipClaims);
        }

        return new AuthSettings(mode, saml, TimeSpan.FromHours(hours), List(section, "Administrators"), List(section, "Auditors"));
    }

    /// <summary>Settings that mean nothing in this mode are an error, so nobody thinks a bundle is protected when it isn't.</summary>
    public void Validate(BundleCatalog catalog, bool usesBundleList)
    {
        if (Mode == AuthMode.None)
        {
            var withRoles = catalog.Entries.FirstOrDefault(e => !e.Roles.IsEmpty);
            if (withRoles is not null || Administrators.Count > 0 || Auditors.Count > 0)
            {
                throw new InvalidOperationException(
                    $"Roles are set{(withRoles is null ? "" : $" on bundle '{withRoles.Id}'")}, but sign-in is off, so they'd protect nothing. Set Compendium:Auth:Mode to Saml, or remove them.");
            }

            return;
        }

        if (catalog.AllowFolderAccess)
        {
            throw new InvalidOperationException(
                "Sign-in needs Compendium:AllowFolderAccess set to false: otherwise anyone signed in could open any folder on the server.");
        }

        if (!usesBundleList)
        {
            throw new InvalidOperationException(
                "Sign-in needs the bundles listed under Compendium:Bundles, each with the groups that may use it.");
        }
    }

    /// <summary>Every group or app role the configuration mentions; a session keeps only these.</summary>
    public IReadOnlySet<string> MentionedMemberships(BundleCatalog catalog) =>
        catalog.Entries.SelectMany(e => e.Roles.All.Concat(e.ReleaseAuthorities)).Concat(Administrators).Concat(Auditors)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static string Required(IConfigurationSection section, string key) =>
        section[key] is { Length: > 0 } value && !string.IsNullOrWhiteSpace(value)
            ? value.Trim()
            : throw new InvalidOperationException($"{section.Path}:{key} is required when Compendium:Auth:Mode is Saml.");

    private static string? PublicUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http" && uri.Query.Length == 0
            ? uri.GetLeftPart(UriPartial.Path).TrimEnd('/')
            : throw new InvalidOperationException($"Compendium:Auth:Saml:PublicUrl '{value}' must be an absolute http(s) URL, such as https://compendium.example.gov.");
    }

    internal static IReadOnlyList<string> List(IConfigurationSection section, string key) =>
        [.. section.GetSection(key).GetChildren().Select(c => c.Value?.Trim()).Where(v => !string.IsNullOrEmpty(v)).Select(v => v!)];
}

/// <summary>The claims Compendium puts in a session, and what it reads from them.</summary>
public static partial class AuthClaims
{
    public const string Member = "compendium:member";
    public const string Expires = "compendium:expires";
    public const string DisplayName = "compendium:display";

    public static IReadOnlySet<string> Memberships(ClaimsPrincipal user) =>
        user.FindAll(Member).Select(c => c.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);

    public static bool IsExpired(ClaimsPrincipal user, DateTimeOffset now) =>
        user.FindFirst(Expires)?.Value is { } value && long.TryParse(value, out var seconds)
            && now >= DateTimeOffset.FromUnixTimeSeconds(seconds);

    /// <summary>Who a write is attributed to in frontmatter and log.md: <c>human:&lt;name&gt;</c> once signed in.</summary>
    public static string Actor(ClaimsPrincipal user, string anonymous) =>
        user.Identity?.IsAuthenticated == true && user.Identity.Name is { Length: > 0 } name
            ? "human:" + UnsafeActorChars().Replace(name, "-")
            : anonymous;

    /// <summary>The actor a typed user name stands for, such as one a folder is shared with.</summary>
    public static string ActorFor(string name)
    {
        var trimmed = name.Trim();
        return trimmed.StartsWith("human:", StringComparison.Ordinal) ? trimmed : "human:" + UnsafeActorChars().Replace(trimmed, "-");
    }

    /// <summary>The name shown in the UI and the audit log.</summary>
    public static string Who(ClaimsPrincipal user) =>
        user.Identity?.IsAuthenticated == true ? user.Identity.Name ?? "unknown" : "anonymous";

    // The actor lands unquoted in a YAML flow mapping ({ by: ..., at: ... }), so keep it to characters that can't end it.
    [GeneratedRegex("[^A-Za-z0-9._@-]")]
    private static partial Regex UnsafeActorChars();
}
