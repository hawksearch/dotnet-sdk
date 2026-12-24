# Versions and changes

## Which version to install

```bash
dotnet add package HawkSearch.Sdk
```

| Version | What it is |
| --- | --- |
| `HawkSearch.Sdk` 1.4.0 (December 2026) | **Use this.** The version these docs and the [examples](https://github.com/hawksearch/dotnet-sdk/tree/main/examples) use. |
| `HawkSearch.Sdk` 1.3.0 (December 2026) | Smart Response follows the facets. 1.4.0 adds to it without changing anything that worked. |
| `HawkSearch.Sdk` 1.2.0 (December 2026) | Smart Response. 1.3.0 adds to it without changing anything that worked. |
| `HawkSearch.Sdk` 1.1.0 (December 2026) | Instant Engage. 1.2.0 adds to it without changing anything that worked. |
| `HawkSearch.Sdk` 1.0.0 (December 2026) | The first version. 1.1.0 adds to it without changing anything that worked. |
| `Hawksearch.NET.SDK` 10.2.6600.x to 13.3.7600.42 | The previous package, on the iDev NuGet feed (`https://nuget.idevdesign.net/nuget`). Its version numbers follow Sitefinity. It's no longer updated. Moving to 1.0 is described [below](#moving-from-hawksearchnetsdk). |

The full list of changes is in the repository's [CHANGELOG.md](https://github.com/hawksearch/dotnet-sdk/blob/main/CHANGELOG.md).

## Works with

| | Tested with |
| --- | --- |
| .NET | 8 (the SDK also targets .NET Standard 2.0) |
| .NET Framework | 4.8, through .NET Standard 2.0 |
| ASP.NET Core | 8 (the web sample) |
| HawkSearch | Search API v2, Recommendations API v2, Tracking API, Indexing API v2, Dashboard API v11 |

## What 1.4.0 added

- **[Smart Search](dotnet-sdk-smart-search):** `SearchRequest.RequestType` (`RequestTypes.ConceptSearch`, `UnifiedSearch`, `ImageSearch`) and `SearchRequest.ImageData`, with `SearchRequest.ToImageData(bytes, contentType)` to make the data URL. `SearchAsync` refuses `ImageData` without `RequestType = ImageSearch` (HawkSearch would ignore the picture).
- **Web sample:** a Keyword / Concept / Unified switch on the search page, and image search from the header (upload, drag and drop, or describe a picture). The browser shrinks the picture before sending it.

Moving from 1.3.0: nothing to change.

## What 1.3.0 added

- **[Smart Response](dotnet-sdk-smart-response) follows the facets:** `AskAsync(query, searchRequest)` and `StreamAsync(query, searchRequest)` send the visitor's search (keyword and facet selections), so the answer only uses items the visitor can see.
- **Web sample:** the answer on the search page follows the selected facets, and paging or sorting doesn't ask again.

Moving from 1.2.0: nothing to change.

## What 1.2.0 added

- **[Smart Response](dotnet-sdk-smart-response):** `client.SmartResponse.AskAsync` (the whole answer) and `StreamAsync` (the answer as it's written), with the settings in `HawkSearchOptions.SmartResponse`. It uses the HawkSearch assistant service, not genai.bridgeline.com.
- **Web sample:** Smart Response on the search page, streamed to the browser as it's written.

Moving from 1.1.0: nothing to change.

## What 1.1.0 added

- **[Instant Engage](dotnet-sdk-instant-engage):** `Search.InstantEngageAsync` (autocomplete with an empty keyword), `IsRecommended` on suggestions, `AutocompleteResponse.IsInstantEngage`, and `AutocompleteItem.GetItemId()` for tracking.
- **Tracking:** `AutocompleteTrendingItemClickAsync` (event 18) and `AutocompleteTrendingCategoryClickAsync` (event 17). `AutocompleteClickAsync` now refuses an empty keyword with `ArgumentException`: the Tracking API rejected those events anyway.
- **Web sample:** Instant Engage in the search box, and the [HawkSearch Assistant](dotnet-sdk-assistant) on every page.

Moving from 1.0.0: nothing to change, unless you called `AutocompleteClickAsync` with an empty keyword (use the Instant Engage events for those clicks).

## What 1.0 changed

- **One client, async throughout:** `HawkSearchClient` with `Search`, `Recommendations`, `Tracking`, `Indexing` and `Fields`. Every call takes a `CancellationToken`. Nothing blocks a thread.
- **Configured by engine name:** the addresses are worked out from the engine, environment and region, instead of five URLs passed to the constructor.
- **Required headers:** sends `X-HawkSearch-ClientGuid`, the visitor's IP address (`X-Forwarded-For`) and User-Agent on every call.
- **New:** recommendations, event tracking, landing-page fields, spelling, redirects, merchandising, `UpdateItemsAsync`, and dependency injection (`AddHawkSearch`).
- **Safer indexing:** `RebuildAsync` runs a full reindex with the checks our connectors use, and only switches search to the new index when they pass. Batches by count and size, totals what was stored, lists fields HawkSearch dropped.
- **Fixed:** the old package didn't declare its Newtonsoft.Json dependency (crash on first call), returned no results unless `MaxPerPage` was set, sent Smart Bar switches where the API ignores them, and crashed on autocomplete with the full response.
- **Removed:** the Exporter and FTP upload (see [Working with Export API](dotnet-sdk-working-with-export-api)).

## Moving from Hawksearch.NET.SDK

1. Replace the package: `dotnet remove package Hawksearch.NET.SDK`, then `dotnet add package HawkSearch.Sdk`. Remove the iDev package source if nothing else uses it. Remove Newtonsoft.Json if you added it only for the old SDK.
2. Replace `new HawksearchClient(...)` with `new HawkSearchClient(new HawkSearchOptions { Engine, ClientGuid, ApiKey })`, created once.
3. Add `await` and `Async` to each call, and pass a `HawkSearchVisitor` to search calls.
4. Replace `SubmitDocument` with `IndexDocument`.

| Hawksearch.NET.SDK | HawkSearch.Sdk |
| --- | --- |
| `Search(SearchQuery)` | `Search.SearchAsync(SearchRequest, visitor)` |
| `Autocomplete(AutocompleteQuery)` | `Search.AutocompleteAsync(AutocompleteRequest, visitor)` |
| `GetIndexes()`, `GetCurrentIndex()` | `Indexing.GetIndexesAsync()`, `Indexing.GetCurrentIndexAsync()` |
| `CreateIndex(fieldDefinitions, suffix)` | `Fields.CreateMissingFieldsAsync(fields)`, then `Indexing.CreateIndexAsync()` |
| `SetCurrentIndex(name)` | `Indexing.SetCurrentIndexAsync(name)` |
| `UnsetCurrentIndex(name)` | Not included: make another index current instead |
| `DeleteIndex(name)` | `Indexing.DeleteIndexAsync(name)` |
| `AddDocuments(name, documents)` | `Indexing.IndexItemsAsync(name, documents)` |
| `RemoveDocument(s)(name, ids)` | `Indexing.DeleteItemsAsync(name, ids)` |
| `RebuildAll(name)` | `Indexing.RebuildAllAsync(name)` |
| `RebuildIndex()` | Not included |
| `UpsertHierarchies`, `GetHierarchies`, `RebuildHierarchies` | The same names with `Async`, on `Indexing` |
| `DeleteHierarchiesByIds(name, ids)`, `DeleteHierarchies(name)` | `Indexing.DeleteHierarchiesAsync(name, ids)`, `Indexing.DeleteAllHierarchiesAsync(name)` |
| `GetFields()`, `GetField(name)`, `CreateFields(definitions)` | `Fields.GetFieldsAsync()`, `Fields.GetFieldAsync(name)`, `Fields.CreateMissingFieldsAsync(fields)` |
| `Exporter`, `ExportScheduler` | Removed |

The repository's [MIGRATING.md](https://github.com/hawksearch/dotnet-sdk/blob/main/MIGRATING.md) has before-and-after code for searching and indexing.

### Things to check after moving

- **Page size:** set `MaxPerPage` to one of the engine's page sizes (24, 48 or 96 on many engines). Other numbers fall back to the default.
- **Smart Bar switches:** the old package sent `BoostAndBury`, `VisibilityRules`, `PersonalizedBoost`, `PopularityBoost` and `ItemPin` as `false` where the API ignored them, so your results didn't depend on them. The new SDK doesn't send them unless you set `SmartBar`.
- **Results:** fields are read with `item.Document.GetValue("field")` instead of the old `Document` object.
