# Instant Engage

Instant Engage shows suggestions **before the visitor types**: when they click into the empty search box, it lists trending products, popular searches and trending categories. As soon as they type, it turns into the usual suggestions.

> **Version 1.1.0 or later** of `HawkSearch.Sdk`.

The web sample in the [SDK repository](https://github.com/hawksearch/dotnet-sdk) has it in its header search box (B2B Demo engine): run it and click into the box.

## Set it up in the Workbench

What appears is chosen by the engine, not by your code. In the HawkSearch Workbench, open **Workbench > Keyword Search > Instant Engage** and turn on the parts you want:

| Part | What it shows |
| --- | --- |
| Trending Categories and Facets | Facet values visitors picked most often from suggestions. |
| Trending Products | Products visitors clicked most often, over the last *n* days. |
| Trending Keywords | The most searched keywords, over the last *n* days. |

"Disable After How Many Characters" says when Instant Engage gives way to normal suggestions. The headings (for example "Trending 3 Product Matches") come from the engine's autocomplete settings.

Trending lists are built from tracking data, so an engine needs [tracking](dotnet-sdk-tracking) and some visits before they fill up. An engine without click data for categories shows products and keywords only.

## Ask for it

Instant Engage is autocomplete with an empty keyword. `InstantEngageAsync` does that:

```csharp
var ie = await hawk.Search.InstantEngageAsync(visitor);

if (ie.IsInstantEngage)
{
    Console.WriteLine(ie.ProductHeading);              // "Trending 3 Product Matches"
    foreach (var p in ie.Products)
        Console.WriteLine($"{p.Title}  {p.Link}  id {p.GetItemId()}");
    foreach (var c in ie.Categories)
        Console.WriteLine($"{c.Title}  {c.FieldQSName}={c.FieldQSValue}");
    foreach (var k in ie.Popular)
        Console.WriteLine(k.Keyword);
}
```

The answer has the same shape as any [autocomplete](dotnet-sdk-searching-operations#autocomplete) answer. What's different:

- Trending products and categories have `IsRecommended` set, and `IsInstantEngage` is true when there are any.
- `Count` is 0: nothing was typed, so nothing matched.
- When Instant Engage is off, the same request returns an error or just the first items in the index. Check `IsInstantEngage` and show nothing when it's false.

## In a search box

Call it from the endpoint your search box already uses for suggestions, when the box is empty. From the web sample's `Program.cs`:

```csharp
app.MapGet("/api/autocomplete", async (string? q, HawkSearchClient hs, VisitorContext vc, CancellationToken ct) =>
{
    var keyword = q?.Trim() ?? "";
    var ac = keyword.Length == 0
        ? await hs.Search.InstantEngageAsync(vc.Visitor, ct)
        : await hs.Search.AutocompleteAsync(keyword, vc.Visitor, ct);
    if (keyword.Length == 0 && !ac.IsInstantEngage)
        return Results.Json(new { products = Array.Empty<object>(), categories = Array.Empty<object>(), popular = Array.Empty<object>() });
    // … turn ac into the list the box shows (see below for the links)
});
```

In the browser, ask for suggestions when the empty box gets focus, and again when the visitor clears it. From the sample's `wwwroot/autocomplete.js`:

```js
input.addEventListener('focus', () => { if (!input.value.trim() && box.hidden) load(''); });
input.addEventListener('input', () => {
    const q = input.value.trim();
    if (q.length === 0) return load('');   // cleared: back to what's trending
    // … the usual suggestions as the visitor types
});
```

What picking each suggestion should do:

| Suggestion | Picking it |
| --- | --- |
| Trending product | Opens the product's page (`Link`). |
| Popular search | Searches for `Keyword` on your search page. Don't use `Url`: it can point at the Workbench preview. |
| Trending category | Shows your search page with that facet value selected (`FieldQSName`, `FieldQSValue`). |

## Tracking

Instant Engage clicks have their own events. Send them from the server, as the sample does, by sending the click through a small endpoint before it goes on to the page:

| Event | Method | When |
| --- | --- | --- |
| Autocomplete trending item click (18) | `AutocompleteTrendingItemClickAsync(visitor, itemId, url)` | A trending product was picked. |
| Autocomplete trending category click (17) | `AutocompleteTrendingCategoryClickAsync(visitor, field, value, url)` | A trending category was picked. |
| Autocomplete click (11) | `AutocompleteClickAsync(visitor, keyword, …)` | A suggestion was picked after typing. Not for Instant Engage: the Tracking API rejects it without the typed keyword, so the SDK throws `ArgumentException` for an empty one. |

```csharp
// A trending product: the link in the box is /go/trending?id=…&u=…
app.MapGet("/go/trending", async (string? id, string u, HawkSearchClient hs, VisitorContext vc, LinkGuard guard, ILogger<Program> log) =>
{
    if (!guard.IsAllowed(u)) return Results.BadRequest("Link not allowed.");
    if (!string.IsNullOrEmpty(id)) await Track(log, () => hs.Tracking.AutocompleteTrendingItemClickAsync(vc.Visitor, id, u));
    return Results.Redirect(u);
});
```

The item ID comes from `GetItemId()`. Autocomplete answers don't include the result's `DocId`, so it reads the document's `id` field, then `key`. If your engine's unique ID is in another field, name it: `p.GetItemId("product_id")`. (`LinkGuard` and `Track` are the sample's helpers: only addresses on the store's own hosts are followed, and a tracking failure never breaks the page.)

## Check your engine

To see what your engine answers, ask it directly (any terminal):

```shell
curl -s -X POST "https://<engine>.searchapi-na.hawksearch.com/api/v2/autocomplete" \
  -H "Content-Type: application/json" \
  -d '{"ClientGuid":"<your Client GUID>","Keyword":"","DisplayFullResponse":true}'
```

| The answer | Means |
| --- | --- |
| `Count` 0, products with `"IsRecommended": true`, `Popular` filled | Instant Engage is on. |
| `"The input provided for the request is invalid"` | Instant Engage is off (this endpoint needs a keyword then). |

Right after Instant Engage is turned on, some answers can still come back the old way for a few minutes while the change reaches every HawkSearch server.

## Related

- [Instant Engage](https://developerdocs.hawksearch.com/docs/instant-engage): the Autocomplete API request and response.
- [Instant Engage in the user guide](https://userguide.hawksearch.com/docs/instant-engage): the Workbench settings.
- [Assistant](dotnet-sdk-assistant): add the HawkSearch Assistant to your pages.
