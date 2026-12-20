// HawkSearch .NET SDK: web sample (ASP.NET Core Razor Pages).
// A server-rendered search page on HawkSearch's public B2B Demo engine: search, facets, sorting, paging, landing
// pages, spelling, autocomplete, a recommendation widget and server-side event tracking.
// Run: dotnet run --project examples/WebSample, then open http://localhost:5162
using HawkSearch.Sdk;
using HawkSearch.Sdk.Tracking;
using Microsoft.AspNetCore.HttpOverrides;
using WebSample;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorPages();
// Engine, Client GUID etc. come from appsettings.json › "HawkSearch". No API key: this site only searches and tracks.
builder.Services.AddHawkSearch(o => builder.Configuration.GetSection("HawkSearch").Bind(o));
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<VisitorContext>();
builder.Services.AddSingleton<LinkGuard>();
// Behind a proxy or load balancer, the visitor's IP arrives in X-Forwarded-For: trust it only from known proxies
// (KnownProxies / KnownNetworks; the default trusts localhost only).
builder.Services.Configure<ForwardedHeadersOptions>(o => o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto);

var app = builder.Build();
app.UseForwardedHeaders();
app.UseStaticFiles();
app.MapRazorPages();

// Autocomplete for the search box (called by wwwroot/autocomplete.js). Returns only what the dropdown needs.
app.MapGet("/api/autocomplete", async (string? q, HawkSearchClient hs, VisitorContext vc, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(q)) return Results.Json(new { products = Array.Empty<object>(), categories = Array.Empty<object>(), popular = Array.Empty<object>() });
    var ac = await hs.Search.AutocompleteAsync(q.Trim(), vc.Visitor, ct);
    string Go(SuggestType type, string name, string? url) =>
        $"/go/ac?kw={Uri.EscapeDataString(q)}&type={(int)type}&name={Uri.EscapeDataString(name)}&u={Uri.EscapeDataString(url ?? "")}";
    return Results.Json(new
    {
        productHeading = ac.ProductHeading,
        popularHeading = ac.PopularHeading,
        categoryHeading = ac.CategoryHeading,
        products = ac.Products.Select(p => new { title = p.Title, image = p.Thumb?.Url, href = Go(SuggestType.TopProductMatches, p.Title, p.Link) })
            .Concat(ac.Content.Select(p => new { title = p.Title, image = p.Thumb?.Url, href = Go(SuggestType.TopContentMatches, p.Title, p.Link) })),
        categories = ac.Categories.Select(c => new { title = c.Title, href = $"/search?q={Uri.EscapeDataString(c.Title)}" }),
        popular = ac.Popular.Select(p => new { title = p.Keyword, href = $"/search?q={Uri.EscapeDataString(p.Keyword)}" }),
    });
});

// Result click: track it, then send the visitor to the product. Only addresses on the store's own hosts are followed.
app.MapGet("/go", async (string u, string id, Guid t, int p, HawkSearchClient hs, VisitorContext vc, LinkGuard guard, ILogger<Program> log) =>
{
    if (!guard.IsAllowed(u)) return Results.BadRequest("Link not allowed.");
    await Track(log, () => hs.Tracking.ClickAsync(vc.Visitor, t, id, p, u, vc.Page));
    return Results.Redirect(u);
});

// Autocomplete click.
app.MapGet("/go/ac", async (string kw, int type, string name, string u, HawkSearchClient hs, VisitorContext vc, LinkGuard guard, ILogger<Program> log) =>
{
    if (!guard.IsAllowed(u)) return Results.BadRequest("Link not allowed.");
    await Track(log, () => hs.Tracking.AutocompleteClickAsync(vc.Visitor, kw, (SuggestType)type, name, u));
    return Results.Redirect(u);
});

// Recommendation click.
app.MapGet("/go/rec", async (Guid w, string id, string req, int i, string u, HawkSearchClient hs, VisitorContext vc, LinkGuard guard, ILogger<Program> log) =>
{
    if (!guard.IsAllowed(u)) return Results.BadRequest("Link not allowed.");
    await Track(log, () => hs.Tracking.RecommendationClickAsync(vc.Visitor, w, id, req, i));
    return Results.Redirect(u);
});

app.Run();

// Tracking must never break a page: log and carry on.
static async Task Track(ILogger log, Func<Task> send)
{
    try { await send(); }
    catch (Exception e) { log.LogWarning(e, "HawkSearch tracking failed"); }
}
