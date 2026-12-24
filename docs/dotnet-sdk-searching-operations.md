# Searching operations

Everything on this page runs in the web sample (`examples/WebSample`, page `Pages/Search.cshtml.cs`) on HawkSearch's B2B Demo engine. Field names such as `name`, `url`, `price` and `manufacturer_name` are that engine's: use your own.

All calls take a `HawkSearchVisitor` (see [HawkSearchClient › The visitor](dotnet-sdk-hawksearchclient#the-visitor)) and an optional `CancellationToken`.

```csharp
using HawkSearch.Sdk;
using HawkSearch.Sdk.Search;            // search and autocomplete
using HawkSearch.Sdk.Recommendations;   // recommendations
```

## Search

```csharp
var result = await hawk.Search.SearchAsync(new SearchRequest
{
    Keyword = "lighting",
    PageNo = 1,
    MaxPerPage = 24,
}, visitor, cancellationToken);
```

What comes back:

| Property | What it holds |
| --- | --- |
| `Results` | The items on this page. `Document` holds the fields: `GetValue("name")` for the first value, `GetValues("category")` for all. `DocId` is the item's id. |
| `Pagination` | `NofResults` (total), `CurrentPage`, `NofPages`, `MaxPerPage`, and `Items` (the page sizes to offer). |
| `Facets` | The filters to show, each with `Name`, `Values` (`Label`, `Value`, `Count`, `Selected`, `Children`). |
| `Selections` | The filters in use, by field. |
| `Sorting.Items` | The sort options (`Label`, `Value`, `Selected`). |
| `AdjustedKeyword`, `DidYouMean` | Spelling: the keyword HawkSearch searched instead, and suggestions. |
| `Redirect.Location` | A keyword redirect set in the Workbench. |
| `Merchandising.Items`, `FeaturedItems.Items` | Banners and featured items from campaigns. |
| `TrackingId` | Pass it to the search and click [tracking](dotnet-sdk-tracking) events. |
| `Extra` | Anything else HawkSearch sent. |

```csharp
foreach (var item in result.Results)
{
    var name = item.Document.GetValue("name");
    var url = item.Document.GetValue("url");
    var price = item.Document.GetValue("price");
}
```

## Page size and paging

- `PageNo` starts at 1.
- **`MaxPerPage` must be one of the engine's page sizes** (its pagination set; on many engines 24, 48 and 96). Any other number is replaced by the default size. Offer the sizes in `result.Pagination.Items`. The SDK refuses 0 or less.
- Leave `MaxPerPage` out to use the engine's default.

## Facets (filters)

Send the visitor's choices in `FacetSelections`, keyed by the facet's field:

```csharp
var result = await hawk.Search.SearchAsync(new SearchRequest
{
    Keyword = "lighting",
    FacetSelections = new Dictionary<string, List<string>>
    {
        ["manufacturer_name"] = new() { "Philips Lighting" },
    },
}, visitor);
```

Build links from the facets HawkSearch returned. Use `facet.SelectionKey` as the key (the facet's parameter name, or its field) and `value.Value` as the value:

```csharp
foreach (var facet in result.Facets.Where(f => f.IsVisible))
    foreach (var v in facet.Values)
        Console.WriteLine($"{facet.Name}: {v.Label} ({v.Count}) → {facet.SelectionKey}={v.Value}");
```

Different facets narrow the results together. How several values of one facet combine (OR or AND) is a facet setting in the Workbench. To exclude a value, prefix it with `-`: `["manufacturer_name"] = new() { "-Philips Lighting" }` (on the B2B Demo engine "lighting" goes from 266 to 231 items).

## Sorting

Set `SortBy` to the `Value` of one of `result.Sorting.Items`. Leave it out for the engine's default (usually relevance).

## Landing pages

A landing page is a Workbench page with its own address, heading, rules and merchandising. Search by its address instead of a keyword:

```csharp
var page = await hawk.Search.SearchAsync(new SearchRequest { CustomUrl = "/lighting/" }, visitor);

var heading = page.PageHeading ?? page.Name;   // "Lighting"
var title = page.HeaderTitle;                  // for <title>
var description = page.MetaDescription;        // for <meta name="description">
```

- Use the address exactly as it is in the Workbench, **including the trailing slash**.
- An address that isn't a landing page still answers `Success = true`, with no results and no `Name`. Treat that as "not found" (the web sample returns a 404):

```csharp
if (page.Pagination.NofResults == 0 && string.IsNullOrEmpty(page.Name) && string.IsNullOrEmpty(page.PageHeading))
    return NotFound();
```

- Facets, sorting and paging work on landing pages as on a search.
- `CustomHtml` holds the page's custom HTML from the Workbench, if it has any.

## Spelling

When a keyword finds nothing, HawkSearch may search a corrected one and say so:

```csharp
var r = await hawk.Search.SearchAsync("drll", visitor);
// r.AdjustedKeyword = "drill"  → "Showing results for drill"
// r.DidYouMean = ["drop", "dual"]
```

Set `IgnoreSpellcheck = true` to search exactly what was typed.

## Keyword redirects

If the Workbench sends a keyword to a page (for example "returns" → your returns page), `result.Redirect.Location` holds the address. Redirect the visitor:

```csharp
if (!string.IsNullOrEmpty(result.Redirect.Location))
    return Redirect(result.Redirect.Location);
```

## Other request options

| Option | What it does |
| --- | --- |
| `RequestType`, `ImageData` | Smart Search: concept, unified or image search instead of a keyword search. See [Smart Search](dotnet-sdk-smart-search). |
| `SearchWithin` | Search inside the current results ("search within"). |
| `Query` | An extra filter, such as `manufacturer_name.Keyword:"Philips Lighting"`. **Add `.Keyword` to the field name:** without it HawkSearch ignores the filter and returns everything, without an error. |
| `BoostQueries` | Raise items matching a query, for this search only. |
| `FieldOverride` / `FacetOverride` | Return only these fields or facets (smaller answers). |
| `SortingSetCode`, `PaginationSetCode` | Use another sorting or pagination set from the Workbench. |
| `IndexName` | Search a specific index instead of the current one. A newly created index can't be searched until it is made current. |
| `SmartBar` | Turn individual ranking features off for this search (`BoostAndBury`, `VisibilityRules`, `PopularityBoost` …). Leave it out normally. |
| `ClientData` | Visitor context: `Custom` values for visibility rules and boosts, `Origin` (latitude and longitude) and `ZipCode` for distance. The visitor ids are added for you. |

## Autocomplete

```csharp
var ac = await hawk.Search.AutocompleteAsync("dri", visitor);

foreach (var p in ac.Products)    // also ac.Content
    Console.WriteLine($"{p.Title}  {p.Link}  {p.Thumb?.Url}");
foreach (var c in ac.Categories)
    Console.WriteLine(c.Title);
foreach (var k in ac.Popular)
    Console.WriteLine(k.Keyword);
```

- `Title` is plain text (HawkSearch's version may contain highlighting HTML).
- `Link` is the item's address. It falls back to the document's `url` field when HawkSearch's own `Url` is empty, which it often is.
- `Popular[].Keyword` is the search term to run. Don't use `Popular[].Url`: it points at the Workbench preview.
- The section headings set in the Workbench are in `ProductHeading`, `ContentHeading`, `CategoryHeading` and `PopularHeading`.

In a web page, call autocomplete from a small endpoint of your own and fetch it from the search box. The web sample's `/api/autocomplete` (in `Program.cs`) and `wwwroot/autocomplete.js` show the whole thing, including keyboard navigation and the autocomplete click event.

To show trending products and popular searches when the visitor clicks into the empty box, see [Instant Engage](dotnet-sdk-instant-engage).

## Recommendations

Show a recommendation widget set up in the Workbench by its GUID:

```csharp
var widget = await hawk.Recommendations.GetWidgetAsync(
    Guid.Parse("425ffd7a-dca4-4f80-a2bd-5faa8410c75f"),
    uniqueId: currentProductId,   // on a product page; null elsewhere
    visitor: visitor);

if (widget != null)
{
    Console.WriteLine(widget.Title);
    foreach (var item in widget.Items)
        Console.WriteLine($"{item.ItemName}  {item.Url}  {item.ImageUrl}  {item.Price}");
}
```

- `GetWidgetItemsAsync` fetches several widgets in one call. Its answer's `RequestId` goes into the recommendation click event.
- `item.GetField("name")` reads other fields of the item (from `CustomDict`).
- Pass the visitor with its `VisitorId`: recommendations such as "recently viewed" depend on it.

## Errors

`SearchAsync` throws `HawkSearchException` when HawkSearch refuses the request or doesn't answer (see [HawkSearchClient › Errors](dotnet-sdk-hawksearchclient#errors)). Show a short message instead of an error page:

```csharp
try { result = await hawk.Search.SearchAsync(request, visitor, ct); }
catch (HawkSearchException e)
{
    logger.LogWarning(e, "Search failed");
    // show "Search is unavailable right now"
}
```
