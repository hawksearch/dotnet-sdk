# Changelog

## 1.4.0 (December 2026)

### New
- Smart Search: `SearchRequest.RequestType` (`RequestTypes.DefaultSearch`, `ConceptSearch`, `UnifiedSearch`,
  `ImageSearch`) and `SearchRequest.ImageData` (the picture as a data URL), with `SearchRequest.ToImageData(bytes,
  contentType)`. An image search takes a picture or a `Keyword` describing one. `SearchAsync` throws
  `ArgumentException` for `ImageData` without `RequestType = ImageSearch`: HawkSearch ignores the picture then.
- Web sample: a Keyword / Concept / Unified switch on the search page (the header box keeps the type), and image search
  from the header: upload or drop a picture (wwwroot/image-search.js shrinks it to 1024 px JPEG in the browser; HawkSearch
  fails on images above about 3.5 MB of base64) or describe one. The server keeps the picture for an hour under a short
  id (`ImageStore`), so facets, paging and Back keep the image search. Console sample: concept and image search.

## 1.3.0 (December 2026)

### New
- Smart Response follows the visitor's facets: `AskAsync(query, searchRequest)` and `StreamAsync(query, searchRequest)`
  send the search (`Keyword`, `FacetSelections`, `SearchWithin`…) as `searchRequestJson`, so the answer only uses items
  the visitor can see. Page, sort and page size are left out. The `(query)` overloads work as before.
- Web sample: `/api/smart-response` passes the page's facets (`f.*`), and the browser keeps a finished answer for the
  same keyword and facets, so paging and sorting don't ask again. Console sample: a facet example.

## 1.2.0 (December 2026)

### New
- Smart Response: `client.SmartResponse.AskAsync(query)` (the whole answer: `Recommendation` and the `Results` it's
  about) and `StreamAsync(query)` (the answer as it's written: `Text`, `Results`, `Done` updates). Calls the HawkSearch
  assistant service (`POST {ApiUrl}/invocations`, `action: "smartResponse"`), not genai.bridgeline.com. Settings:
  `HawkSearchOptions.SmartResponse` (`AccountId`, `AgentId`; `ApiUrl` and `SearchEndpoint` optional).
- Web sample: Smart Response on the search page, streamed through `/api/smart-response`. Console sample: `AskAsync`.

## 1.1.0 (December 2026)

### New
- Instant Engage: `Search.InstantEngageAsync` (autocomplete with an empty keyword), `IsRecommended` on
  `AutocompleteItem` and `AutocompleteCategory`, `AutocompleteResponse.IsInstantEngage`, and
  `AutocompleteItem.GetItemId(fields)` (autocomplete answers have no `DocId`: falls back to `id`, then `key`).
- Tracking: `AutocompleteTrendingItemClickAsync` (event 18) and `AutocompleteTrendingCategoryClickAsync` (event 17).
- Web sample: Instant Engage in the header search box (`/go/trending`, `/go/trending-category` track the clicks), and
  the HawkSearch Assistant widget on every page (site look, product-card field mapping).

### Changed
- `AutocompleteClickAsync` throws `ArgumentException` for an empty keyword. The Tracking API answers HTTP 400 for it.

## 1.0.0 (December 2026)

First version of `HawkSearch.Sdk`. It replaces `Hawksearch.NET.SDK` (`HawksearchClient`, iDev NuGet feed, last
version 13.3.7600.42). See [MIGRATING.md](MIGRATING.md).

### New
- One `HawkSearchClient` with `Search`, `Recommendations`, `Tracking`, `Indexing` and `Fields`.
- Async everywhere, with `CancellationToken`s and a per-call timeout (`HawkSearchOptions.Timeout`).
- Addresses worked out from `Engine`, `Environment` (Production, Test, Development) and `Region`; each one can still
  be set by hand.
- Sends `X-HawkSearch-ClientGuid`, `X-Forwarded-For` and `User-Agent` on every call (`HawkSearchVisitor`).
- `AddHawkSearch(...)` for ASP.NET Core dependency injection, using `IHttpClientFactory`.
- Recommendations (`GetWidgetItemsAsync`, `GetWidgetAsync`).
- Event tracking: page load, search, click, add to cart (one or many), sale, rate, banner click and impression,
  recommendation click, autocomplete click, and identify.
- Landing-page fields on the search response (`Name`, `PageHeading`, `MetaDescription`, `CustomHtml`, …), spelling
  (`AdjustedKeyword`, `DidYouMean`), redirects, merchandising banners and featured items.
- `Indexing.RebuildAsync`: a safe full reindex in one call. It clears leftover indexes, creates a new one, sends the
  hierarchy and items, checks what was stored (and `MinimumItems`), rebuilds, switches, checks search, and switches back
  if search finds nothing. The previous index is kept as a fallback.
- `IndexingResult` totals what HawkSearch stored and lists the fields it ignored; `ThrowIfFailed()` stops a run on any
  rejected item.
- `Fields.CreateMissingFieldsAsync` creates only the fields the engine lacks.
- Typed errors: `HawkSearchException` with the status code and response body.
- Every property HawkSearch returns that isn't modelled is kept (`Extra`), so new API fields aren't lost.

### Fixed (compared with Hawksearch.NET.SDK)
- No more `FileNotFoundException` for Newtonsoft.Json: dependencies are declared, and Newtonsoft isn't used.
- Autocomplete with the full response works (product thumbnails are objects; the old package expected text and threw).
- No page of zero results: `MaxPerPage` is only sent when you set it, and 0 or less is refused.
- Smart Bar switches are sent where the API reads them (`SmartBar`), and only when you set them.
- No `.Result` blocking calls (deadlocks in classic ASP.NET).

### Removed
- The Exporter (feed text files and FTP upload) and its scheduler. It belonged to the Sitefinity and Kentico
  connectors; use the Indexing API instead.
- `UnsetCurrentIndex` and `RebuildIndex` (not needed with the index-swap flow; see MIGRATING.md).
