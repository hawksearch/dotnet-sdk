# Tracking

HawkSearch uses events from your site for its reports, for recommendations and for AI ranking. With a server-rendered site, send them from the server with `hawk.Tracking`. If your pages also load HawkSearch's JavaScript tracking, pick one of the two for each event so nothing is counted twice.

```csharp
using HawkSearch.Sdk;
using HawkSearch.Sdk.Tracking;
```

## Before you send events

Every event needs a visitor with all four values:

```csharp
var visitor = new HawkSearchVisitor
{
    IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString(),
    UserAgent = Request.Headers.UserAgent.ToString(),
    VisitorId = visitorId,   // Guid from a cookie that lasts about a year
    VisitId = visitId,       // Guid from a cookie that lasts one visit
};
```

The web sample's `VisitorContext.cs` creates both cookies when they're missing. Use the same ids in your searches, so HawkSearch can connect searches and clicks.

> **A 200 doesn't prove an event arrived.** The tracking service answers 200 even for a wrong Client GUID. Check new events in the Workbench's tracking reports before you rely on them.

Tracking should never break a page. Catch and log errors:

```csharp
try { await hawk.Tracking.PageLoadAsync(visitor, PageType.Other, page: pageInfo); }
catch (Exception e) { logger.LogWarning(e, "HawkSearch tracking failed"); }
```

## The events

| Event | Method | When |
| --- | --- | --- |
| Page load | `PageLoadAsync(visitor, pageType, uniqueId, page)` | Every page. `PageType.Item` with the product's id on product pages, `Landing`, `Cart`, `Order` or `Other` elsewhere. |
| Search | `SearchAsync(visitor, trackingId, queryId, type, page)` | After each search page is shown. |
| Click | `ClickAsync(visitor, trackingId, uniqueId, position, url, page)` | A result was clicked. |
| Add to cart | `AddToCartAsync(visitor, item)` / `AddToCartMultipleAsync(visitor, items)` | Items went into the cart. |
| Sale | `SaleAsync(visitor, orderNo, items, total, subTotal, tax, currency)` | On the order confirmation. |
| Rate | `RateAsync(visitor, uniqueId, value)` | A product was rated 1 to 5. |
| Banner | `BannerImpressionAsync` / `BannerClickAsync(visitor, trackingId, bannerId, campaignId)` | A merchandising banner was shown or clicked. |
| Recommendation click | `RecommendationClickAsync(visitor, widgetGuid, uniqueId, requestId, itemIndex)` | A recommended item was clicked. |
| Autocomplete click | `AutocompleteClickAsync(visitor, keyword, suggestType, name, url)` | A suggestion was clicked after typing (the keyword is required). |
| Instant Engage clicks | `AutocompleteTrendingItemClickAsync(visitor, itemId, url)` / `AutocompleteTrendingCategoryClickAsync(visitor, field, value, url)` | A trending product or category was clicked before typing. See [Instant Engage](dotnet-sdk-instant-engage#tracking). 1.1.0. |
| Identify | `IdentifyAsync(visitor, userId)` | A visitor signed in. Needs the API key. |

`page` is an optional `PageInfo` with `RequestPath` and `QueryString`.

## Search and click

```csharp
// After showing the results
if (result.TrackingId is Guid trackingId)
    await hawk.Tracking.SearchAsync(visitor, trackingId, queryId,
        isRefinement ? SearchType.Refinement : SearchType.Initial, pageInfo);
```

- `trackingId` comes from the search response.
- `queryId` is a `Guid` you make: a new one for a new keyword, the same one while the visitor filters, sorts or pages through it (`SearchType.Refinement`). The web sample keeps it in a cookie and marks refinement links with `r=1`.

Clicks need the result's position on the whole list, starting at 1:

```csharp
var position = indexOnPage + 1 + result.Pagination.MaxPerPage * (result.Pagination.CurrentPage - 1);
await hawk.Tracking.ClickAsync(visitor, trackingId, item.DocId, position, url, pageInfo);
```

The click happens in the browser and the visitor leaves the page. The web sample links each result to its own `/go` address, which sends the click and then redirects to the product. It only follows addresses on the store's own hosts (`Sample:LinkHosts`), so `/go` can't be used to send visitors elsewhere.

## Cart and sale

```csharp
await hawk.Tracking.AddToCartAsync(visitor, new CartItem { UniqueId = "119975", Price = 6.40m, Quantity = 2, Currency = "USD" });

await hawk.Tracking.SaleAsync(visitor, orderNo: "100045",
    items: new[] { new SaleItem { UniqueId = "119975", ItemPrice = 6.40m, Quantity = 2 } },
    total: 13.83m, subTotal: 12.80m, tax: 1.03m, currency: "USD");
```

`UniqueId` is the item's id in HawkSearch (the primary key field you index). Send the sale once per order, on the confirmation page or when the order is placed.

## Recommendations and autocomplete

```csharp
var recs = await hawk.Recommendations.GetWidgetItemsAsync(new[] { widgetGuid }, visitor: visitor);
// when an item is clicked:
await hawk.Tracking.RecommendationClickAsync(visitor, widgetGuid, item.Id!, recs.RequestId!, item.ItemIndex);

// a product suggestion was clicked:
await hawk.Tracking.AutocompleteClickAsync(visitor, "dri", SuggestType.TopProductMatches, suggestion.Title, suggestion.Link!);
```

## Other events

`SendAsync(eventType, visitor, eventData)` sends any event type with your own data, for events this SDK doesn't wrap. The SDK encodes the data as HawkSearch expects.
