// HawkSearch .NET SDK: web sample (ASP.NET Core Razor Pages).
// A server-rendered search page on HawkSearch's public B2B Demo engine: search, facets, sorting, paging, landing
// pages, spelling, autocomplete with Instant Engage, Smart Search (concept, unified and image search), Smart Response,
// a recommendation widget, server-side event tracking and the HawkSearch Assistant (AI chat widget).
// Run: dotnet run --project examples/WebSample, then open http://localhost:5162
using HawkSearch.Sdk;
using HawkSearch.Sdk.Search;
using HawkSearch.Sdk.SmartResponse;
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
builder.Services.AddSingleton<ImageStore>();
// Behind a proxy or load balancer, the visitor's IP arrives in X-Forwarded-For: trust it only from known proxies
// (KnownProxies / KnownNetworks; the default trusts localhost only).
builder.Services.Configure<ForwardedHeadersOptions>(o => o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto);

var app = builder.Build();
app.UseForwardedHeaders();
app.UseStaticFiles();
app.MapRazorPages();

// Autocomplete for the search box (called by wwwroot/autocomplete.js). Returns only what the dropdown needs.
// An empty box asks for Instant Engage: trending products, popular searches and trending categories.
app.MapGet("/api/autocomplete", async (string? q, HawkSearchClient hs, VisitorContext vc, CancellationToken ct) =>
{
    var keyword = q?.Trim() ?? "";
    var ac = keyword.Length == 0
        ? await hs.Search.InstantEngageAsync(vc.Visitor, ct)
        : await hs.Search.AutocompleteAsync(keyword, vc.Visitor, ct);
    // An engine without Instant Engage answers an empty keyword with ordinary items (or an error): show nothing then
    if (keyword.Length == 0 && !ac.IsInstantEngage)
        return Results.Json(new { products = Array.Empty<object>(), categories = Array.Empty<object>(), popular = Array.Empty<object>() });

    string E(string? s) => Uri.EscapeDataString(s ?? "");
    // Links go through /go/… so the click is tracked: typed suggestions with event 11, Instant Engage with 18 and 17
    string Product(AutocompleteItem p, SuggestType type) => p.IsRecommended
        ? $"/go/trending?id={E(p.GetItemId())}&u={E(p.Link)}"
        : $"/go/ac?kw={E(keyword)}&type={(int)type}&name={E(p.Title)}&u={E(p.Link)}";
    string Category(AutocompleteCategory c) => c.IsRecommended && !string.IsNullOrEmpty(c.FieldQSName)
        ? $"/go/trending-category?f={E(c.FieldQSName)}&v={E(Uri.UnescapeDataString(c.FieldQSValue ?? ""))}"
        : $"/search?q={E(c.Title)}";
    return Results.Json(new
    {
        productHeading = ac.ProductHeading,
        popularHeading = ac.PopularHeading,
        categoryHeading = ac.CategoryHeading,
        products = ac.Products.Select(p => new { title = p.Title, image = p.Thumb?.Url, href = Product(p, SuggestType.TopProductMatches) })
            .Concat(ac.Content.Select(p => new { title = p.Title, image = p.Thumb?.Url, href = Product(p, SuggestType.TopContentMatches) })),
        categories = ac.Categories.Select(c => new { title = c.Title, href = Category(c) }),
        popular = ac.Popular.Select(p => new { title = p.Keyword, href = $"/search?q={E(p.Keyword)}" }),
    });
});

// Smart Response for the search page (called by wwwroot/smart-response.js with the page's own query string). Sends the
// answer to the browser as it's written, as server-sent events: "text" (a few words), "results" (the items it's about),
// then "done" (or "failed"). The visitor's facets go with it, so the answer only uses items that match them.
app.MapGet("/api/smart-response", async (string? q, HawkSearchClient hs, HttpContext http, ILogger<Program> log, CancellationToken ct) =>
{
    http.Response.ContentType = "text/event-stream";
    http.Response.Headers.CacheControl = "no-cache";
    async Task Send(string name, object data)
    {
        await http.Response.WriteAsync($"event: {name}\ndata: {System.Text.Json.JsonSerializer.Serialize(data)}\n\n", ct);
        await http.Response.Body.FlushAsync(ct);
    }

    var keyword = q?.Trim() ?? "";
    if (keyword.Length < 3 || hs.Options.SmartResponse == null) { await Send("done", new { }); return; }
    try
    {
        var facets = WebSample.Pages.SearchModel.FacetsFrom(http.Request.Query);
        var search = new SearchRequest { Keyword = keyword, FacetSelections = facets.Count > 0 ? facets : null };
        await foreach (var update in hs.SmartResponse.StreamAsync(keyword, search, ct))
        {
            if (update.Kind == SmartResponseUpdateKind.Text) await Send("text", new { delta = update.Delta });
            else if (update.Kind == SmartResponseUpdateKind.Results)
                await Send("results", update.Results.Take(3).Select(i => new
                {
                    title = System.Net.WebUtility.HtmlDecode(i.GetField("name") ?? ""), // this engine's names contain &reg; etc.
                    href = i.GetField("url"),
                    image = i.GetField("imageurl"),
                    price = i.GetField("price"),
                    reason = i.Reason,
                }));
            else await Send("done", new { });
        }
    }
    catch (OperationCanceledException) when (ct.IsCancellationRequested) { } // the visitor left the page
    catch (Exception e)
    {
        // The results are already on the page: log it and leave the answer out
        log.LogWarning(e, "Smart Response failed");
        await Send("failed", new { });
    }
});

// Image search: the picture from the "Search by image" form. wwwroot/image-search.js shrinks it in the browser first
// (1024 px JPEG, about 100–300 KB): HawkSearch fails on images above about 3.5 MB of base64. The picture is kept under a
// short id and the visitor goes on to /search?requestType=ImageSearch&img=<id>. Without JavaScript the form posts the
// original file, so only smaller pictures work.
app.MapPost("/image-search", async (HttpRequest request, ImageStore images, CancellationToken ct) =>
{
    var fromScript = request.Headers.Accept.ToString().Contains("application/json");
    IResult Fail(string message) => fromScript ? Results.Json(new { error = message }, statusCode: 400) : Results.Text(message, statusCode: 400);

    if (!request.HasFormContentType) return Fail("Choose a picture.");
    var file = (await request.ReadFormAsync(ct)).Files["image"];
    if (file == null || file.Length == 0) return Fail("Choose a picture.");
    if (file.ContentType is not ("image/jpeg" or "image/png" or "image/webp")) return Fail("Use a JPEG, PNG or WebP picture.");
    if (file.Length > 2_500_000) return Fail("That picture is too large (over 2.5 MB). With JavaScript on, the page shrinks it before sending it.");

    using var bytes = new MemoryStream();
    await file.CopyToAsync(bytes, ct);
    var id = images.Add(SearchRequest.ToImageData(bytes.ToArray(), file.ContentType));
    var url = "/search?requestType=ImageSearch&img=" + id;
    return fromScript ? Results.Json(new { url }) : Results.Redirect(url);
});

// The uploaded picture, shown on the search page above its results.
app.MapGet("/image-search/{id}", (string id, ImageStore images) =>
{
    var data = images.Get(id);
    if (data == null) return Results.NotFound();
    var comma = data.IndexOf(',');
    var type = data[5..data.IndexOf(';')]; // "data:image/jpeg;base64,…"
    return Results.File(Convert.FromBase64String(data[(comma + 1)..]), type);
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

// Instant Engage: a trending product was clicked.
app.MapGet("/go/trending", async (string? id, string u, HawkSearchClient hs, VisitorContext vc, LinkGuard guard, ILogger<Program> log) =>
{
    if (!guard.IsAllowed(u)) return Results.BadRequest("Link not allowed.");
    if (!string.IsNullOrEmpty(id)) await Track(log, () => hs.Tracking.AutocompleteTrendingItemClickAsync(vc.Visitor, id, u));
    return Results.Redirect(u);
});

// Instant Engage: a trending category was clicked. Shows the category on this site's search page.
app.MapGet("/go/trending-category", async (string f, string v, HawkSearchClient hs, VisitorContext vc, ILogger<Program> log) =>
{
    var target = $"/search?f.{Uri.EscapeDataString(f)}={Uri.EscapeDataString(v)}";
    await Track(log, () => hs.Tracking.AutocompleteTrendingCategoryClickAsync(vc.Visitor, f, v, target));
    return Results.Redirect(target);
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
