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
}

/// <summary>One user's view of the catalog in a page: the bundles they may read and the one they're working in.</summary>
public sealed class BundleService(
    BundleAccess access,
    BundleSelection selection,
    AuthenticationStateProvider authentication,
    IHttpContextAccessor httpContext)
{
    public const string CookieName = "compendium-bundle";

    private ClaimsPrincipal _user = new();
    private BundleEntry? _current;
    private bool _ready;

    public IReadOnlyList<BundleEntry> Available => access.Available(_user);
    public BundleEntry? Current => _current;
    public Bundle? CurrentBundle => _current is null ? null : access.Catalog.Load(_current);
    public string? BundlePath => _current?.Root;
    public bool AllowFolderAccess => access.Catalog.AllowFolderAccess;

    /// <summary>Picks the user's bundle: the one they chose if they may still read it, otherwise the first they may.</summary>
    public async Task InitializeAsync()
    {
        if (_ready)
        {
            return;
        }

        _user = (await authentication.GetAuthenticationStateAsync()).User;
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
