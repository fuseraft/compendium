using Compendium.Web.Components;
using Compendium.Web.Services;
using DotNetEnv;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Mvc;

Env.Load();

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents()
    .RegisterPersistentService<BundleSelection>(RenderMode.InteractiveServer);

builder.Services.AddControllers();

builder.Services.AddSingleton<LlmConfigService>(sp =>
{
    var config = sp.GetRequiredService<IConfiguration>();
    var service = new LlmConfigService();
    // Load from persistent storage first — this is the store shared with
    // `compendium init` and the CLI, so either one configures both surfaces.
    service.LoadAsync().GetAwaiter().GetResult();
    // Fallback to appsettings.json if nothing was persisted yet.
    service.LoadFromConfiguration(config);
    return service;
});

var auth = AuthSettings.FromConfiguration(builder.Configuration);
builder.Services.AddSingleton(auth);
builder.Services.AddSingleton(sp => AuditLog.FromConfiguration(
    sp.GetRequiredService<IConfiguration>(), auth, sp.GetRequiredService<IWebHostEnvironment>().ContentRootPath));
builder.Services.AddSingleton(sp => BookmarkStore.FromConfiguration(
    sp.GetRequiredService<IConfiguration>(), sp.GetRequiredService<IWebHostEnvironment>().ContentRootPath));
builder.Services.AddSingleton(sp => UsageStore.FromConfiguration(
    sp.GetRequiredService<IConfiguration>(), sp.GetRequiredService<IWebHostEnvironment>().ContentRootPath));
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton(sp => BundleCatalog.FromConfiguration(sp.GetRequiredService<IConfiguration>()));
builder.Services.AddSingleton<BundleAccess>();
builder.Services.AddCompendiumAuth(auth);
builder.Services.AddScoped<BundleSelection>();
builder.Services.AddScoped<BundleService>();

builder.Services.AddSingleton<IngestionService>();

var app = builder.Build();

// A bad bundle list or auth setting should stop the server now, not fail the first request.
auth.Validate(app.Services.GetRequiredService<BundleCatalog>(), app.Services.GetRequiredService<BundleCatalog>().FromBundleList);
app.Services.GetRequiredService<AuditLog>();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

// Only rewrite non-API status pages — API controllers return JSON bodies
// (including 404/409) that must not be replaced by the Blazor not-found page.
app.UseWhen(
    ctx => !ctx.Request.Path.StartsWithSegments("/api"),
    branch => branch.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true));

app.UseHttpsRedirection();

if (auth.SignInRequired)
{
    app.UseAuthentication();
    app.UseAuthorization();
}

app.UseAntiforgery();

// The sign-in, signed-out and error pages need their styles before anyone has signed in.
app.MapStaticAssets().AllowAnonymous();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.MapCompendiumAuth(auth);

app.MapControllers();

// Every page reads the user's bundle from this cookie, and checks it against what they may read each time.
app.MapPost("/bundles/select", ([FromForm] string id, HttpContext context, BundleAccess access, AuditLog audit) =>
{
    if (access.Find(context.User, id) is null)
    {
        audit.Write(AuditFor(context, "select-bundle") with { Outcome = "not-found", Target = id });
        return Results.NotFound();
    }

    audit.Write(AuditFor(context, "select-bundle") with { Bundle = id });
    context.Response.Cookies.Append(BundleService.CookieName, id, new CookieOptions
    {
        HttpOnly = true,
        SameSite = SameSiteMode.Strict,
        Secure = context.Request.IsHttps,
        IsEssential = true,
    });
    return Results.Redirect("/");
});

app.Run();

static AuditEvent AuditFor(HttpContext context, string action) => new()
{
    At = DateTimeOffset.UtcNow,
    Actor = AuthClaims.Who(context.User),
    Action = action,
    Ip = context.Connection.RemoteIpAddress?.ToString(),
};

// Exposes the entry assembly to WebApplicationFactory in integration tests.
public partial class Program;
