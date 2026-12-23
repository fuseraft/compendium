using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;

namespace Compendium.Web.Services;

/// <summary>Sign-in wiring: the session cookie, the rule that every page needs a signed-in user, and the /saml endpoints.</summary>
public static class AuthEndpoints
{
    public const string AuthCookie = "compendium-auth";

    public static IServiceCollection AddCompendiumAuth(this IServiceCollection services, AuthSettings auth)
    {
        if (!auth.SignInRequired)
        {
            services.AddSingleton<IBundleAccessPolicy, OpenAccessPolicy>();
            return services;
        }

        services.AddSingleton<IBundleAccessPolicy, MembershipAccessPolicy>();
        services.AddMemoryCache();
        services.AddSingleton<SamlService>();
        services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
            .AddCookie(options =>
            {
                options.Cookie.Name = AuthCookie;
                options.Cookie.HttpOnly = true;
                // Lax: the identity provider posts back from another site, then the redirect home must carry the cookie.
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
                options.ExpireTimeSpan = auth.Session;
                options.SlidingExpiration = false;
                options.LoginPath = "/saml/login";
                options.AccessDeniedPath = "/access-denied";
                options.Events.OnRedirectToLogin = context => ApiOrRedirect(context, StatusCodes.Status401Unauthorized);
                options.Events.OnRedirectToAccessDenied = context => ApiOrRedirect(context, StatusCodes.Status403Forbidden);
                options.Events.OnValidatePrincipal = context =>
                {
                    if (context.Principal is { } user && AuthClaims.IsExpired(user, DateTimeOffset.UtcNow))
                    {
                        context.RejectPrincipal();
                    }

                    return Task.CompletedTask;
                };
            });
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
        return services;
    }

    public static void MapCompendiumAuth(this WebApplication app, AuthSettings auth)
    {
        if (!auth.SignInRequired)
        {
            return;
        }

        var saml = app.MapGroup("/saml").AllowAnonymous();

        saml.MapGet("/login", (HttpContext context, SamlService service, string? returnUrl) =>
        {
            // Query names match regardless of case, so this also takes the cookie handler's ReturnUrl.
            var target = SamlService.SafeReturnUrl(returnUrl);
            if (context.User.Identity?.IsAuthenticated == true)
            {
                return Results.LocalRedirect(target);
            }

            try
            {
                return Results.Redirect(service.LoginRedirect(AcsUrl(context, auth), target));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                context.RequestServices.GetRequiredService<ILogger<SamlService>>()
                    .LogError(ex, "Couldn't start a sign-in.");
                return Results.LocalRedirect($"/sign-in-error?reason={SignInFailure.Unavailable}");
            }
        });

        // The identity provider posts here from its own site, so this can't carry an antiforgery token: the signed, solicited response is the proof.
        saml.MapPost("/acs", async (HttpContext context, SamlService service, AuditLog audit) =>
        {
            var outcome = service.HandleResponse(context.Request, DateTimeOffset.UtcNow);
            if (outcome.User is null)
            {
                audit.Write(Audit(context, "anonymous", "sign-in") with { Outcome = "refused", Detail = outcome.Failure.ToString() });
                return Results.LocalRedirect($"/sign-in-error?reason={outcome.Failure}");
            }

            await context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, outcome.User);
            audit.Write(Audit(context, AuthClaims.Who(outcome.User), "sign-in"));
            return Results.LocalRedirect(outcome.ReturnUrl);
        }).DisableAntiforgery();

        saml.MapGet("/metadata", (HttpContext context, SamlService service) =>
            Results.Content(service.Metadata(AcsUrl(context, auth)), "application/samlmetadata+xml"));

        app.MapPost("/sign-out", async (HttpContext context, AuditLog audit) =>
        {
            audit.Write(Audit(context, AuthClaims.Who(context.User), "sign-out"));
            await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.LocalRedirect("/signed-out");
        });
    }

    /// <summary>Where the identity provider sends its answer: the configured public URL, so a reverse proxy can't change it.</summary>
    public static Uri AcsUrl(HttpContext context, AuthSettings auth) =>
        auth.Saml?.PublicUrl is { } publicUrl
            ? new Uri(publicUrl.TrimEnd('/') + "/saml/acs")
            : new Uri($"{context.Request.Scheme}://{context.Request.Host}{context.Request.PathBase}/saml/acs");

    private static AuditEvent Audit(HttpContext context, string actor, string action) => new()
    {
        At = DateTimeOffset.UtcNow,
        Actor = actor,
        Action = action,
        Ip = context.Connection.RemoteIpAddress?.ToString(),
    };

    // A script calling the API gets a status code; a browser gets sent to sign in.
    private static Task ApiOrRedirect(RedirectContext<CookieAuthenticationOptions> context, int status)
    {
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            context.Response.StatusCode = status;
            return Task.CompletedTask;
        }

        context.Response.Redirect(context.RedirectUri);
        return Task.CompletedTask;
    }
}
