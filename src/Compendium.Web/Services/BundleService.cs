using System.Security.Claims;
using Compendium.Okf;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;

namespace Compendium.Web.Services;

/// <summary>The bundle a page works in, carried from the prerender to the interactive circuit.</summary>
public sealed class BundleSelection
{
    [PersistentState]
    public string? BundleId { get; set; }

    // The circuit has no request of its own, so the audit log takes the address from the prerender.
    [PersistentState]
    public string? ClientIp { get; set; }
}

/// <summary>One user's view of the catalog in a page: the bundles they may read and the one they're working in.</summary>
public sealed class BundleService(
    BundleAccess access,
    BundleSelection selection,
    AuthenticationStateProvider authentication,
    IHttpContextAccessor httpContext,
    AuthSettings auth,
    AuditLog audit)
{
    public const string CookieName = "compendium-bundle";

    private ClaimsPrincipal _user = new();
    private BundleEntry? _current;
    private bool _ready;

    public IReadOnlyList<BundleEntry> Available => SessionEnded ? [] : access.Available(_user);
    public BundleEntry? Current => SessionEnded ? null : _current;
    public Bundle? CurrentBundle => Current is { } current ? access.Catalog.Load(current) : null;
    public string? BundlePath => Current?.Root;
    public bool AllowFolderAccess => access.Catalog.AllowFolderAccess;
    public bool SignInRequired => auth.SignInRequired;
    public bool AuditEnabled => audit.Enabled;

    /// <summary>The signed-in user's name, or null without sign-in.</summary>
    public string? UserName => auth.SignInRequired ? _user.Identity?.Name : null;

    public string? UserDisplayName => _user.FindFirst(AuthClaims.DisplayName)?.Value ?? UserName;

    /// <summary>Who this page's writes are attributed to.</summary>
    public string Actor => AuthClaims.Actor(_user, "user:web-ui");

    /// <summary>The user's role in the current bundle, or null.</summary>
    public BundleRole? Role => Current is { } current ? access.RoleIn(_user, current) : null;

    public bool Can(BundleRole role) => Role >= role;

    public bool IsReleaseAuthority => !SessionEnded && Current is { } current && access.IsReleaseAuthority(_user, current);

    public IReadOnlyList<BundleEntry> ReleaseTargets => !SessionEnded && Current is { } current ? access.ReleaseTargets(_user, current) : [];

    /// <summary>
    /// The bundle a release from here goes to, if it's still served with a lower level. Unlike <see cref="ReleaseTargets"/>,
    /// it doesn't need the user to read it: an authority approves what leaves, not what's already there.
    /// </summary>
    public BundleEntry? ReleaseTargetEntry(string id) =>
        Current is { Level: { } level } && access.Catalog.Find(id) is { } target && target.Level < level ? target : null;

    /// <summary>Reloads another bundle after a change written to it from here, such as a released copy.</summary>
    public void ReloadBundle(BundleEntry entry) => access.Catalog.Reload(entry);

    public bool Has(GlobalRole role) => !SessionEnded && access.Has(_user, role);

    // A circuit outlives the cookie that started it; once the session is over it stops showing content.
    private bool SessionEnded => auth.SignInRequired && AuthClaims.IsExpired(_user, DateTimeOffset.UtcNow);

    /// <summary>Approving needs the Reviewer role and someone else's draft: with sign-in on, nobody approves their own work.</summary>
    public bool CanApprove(Concept concept) =>
        Can(BundleRole.Reviewer) && !(auth.SignInRequired && GeneratedBy(concept) == Actor);

    /// <summary>Rejecting a draft is a review; deleting reviewed work is a curator's call.</summary>
    public bool CanDelete(Concept concept) =>
        Can(string.Equals(concept.Status, "draft", StringComparison.OrdinalIgnoreCase) ? BundleRole.Reviewer : BundleRole.Curator);

    public void Audit(string action, string? target = null, string? detail = null, string outcome = "ok") =>
        audit.Write(new AuditEvent
        {
            At = DateTimeOffset.UtcNow,
            Actor = AuthClaims.Who(_user) is "anonymous" && !auth.SignInRequired ? "local" : AuthClaims.Who(_user),
            Action = action,
            Outcome = outcome,
            Bundle = _current?.Id,
            Target = target,
            Detail = detail,
            Ip = selection.ClientIp,
        });

    public static string? GeneratedBy(Concept concept) =>
        concept.Frontmatter.TryGetValue("generated", out var generated) && generated is IDictionary<object, object> map
            && map.TryGetValue("by", out var by)
            ? by?.ToString()
            : null;

    /// <summary>Picks the user's bundle: the one they chose if they may still read it, otherwise the first they may.</summary>
    public async Task InitializeAsync()
    {
        if (_ready)
        {
            return;
        }

        _user = (await authentication.GetAuthenticationStateAsync()).User;
        selection.ClientIp ??= httpContext.HttpContext?.Connection.RemoteIpAddress?.ToString();
        // A prerender has the request and its cookie; the circuit that follows gets the id persisted from it.
        var chosen = selection.BundleId ?? httpContext.HttpContext?.Request.Cookies[CookieName];
        _current = access.Find(_user, chosen) ?? Available.FirstOrDefault();
        selection.BundleId = _current?.Id;
        _ready = true;
    }

    /// <summary>Opens a server folder as a bundle and works in it. Only on a server that allows folder access.</summary>
    public BundleEntry OpenFolder(string path)
    {
        var entry = access.Catalog.OpenFolder(path);
        _current = access.Find(_user, entry.Id) ?? throw new InvalidOperationException("You can't open that bundle.");
        selection.BundleId = _current.Id;
        return _current;
    }

    public void ReloadBundle()
    {
        if (_current is not null)
        {
            access.Catalog.Reload(_current);
        }
    }

    public List<string> GetConceptTypes() =>
        CurrentBundle is { } bundle
            ? [.. bundle.Concepts.Values.Select(c => c.Type).Distinct().OrderBy(t => t)]
            : [];

    // Read fresh each call: the spec isn't part of the in-memory Bundle.
    public BundleConfig GetBundleConfig() =>
        _current is null ? BundleConfig.Unconstrained : BundleConfig.Load(_current.Root);
}
