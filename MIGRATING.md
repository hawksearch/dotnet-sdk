# Moving from Hawksearch.NET.SDK to HawkSearch.Sdk

`Hawksearch.NET.SDK` (namespace `Hawksearch.SDK`, class `HawksearchClient`) came from the iDev NuGet feed
(`https://nuget.idevdesign.net/nuget`), for .NET Framework 4.8, with versions numbered after Sitefinity
(10.2.6600.x to 13.3.7600.42). `HawkSearch.Sdk` replaces it. Both can be installed side by side while you move,
because their namespaces differ (`Hawksearch.SDK` vs `HawkSearch.Sdk`).

## 1. Packages

```bash
dotnet remove package Hawksearch.NET.SDK
dotnet remove package Newtonsoft.Json      # only if you added it just for the old SDK
dotnet add package HawkSearch.Sdk
```

Works on .NET Framework 4.6.2 and later (through .NET Standard 2.0) and on .NET 8 and later.

## 2. The client

Before: five addresses, the Client GUID and the API key. (The old docs listed six arguments. The package actually
has seven: `baseHierarchyUrl` is the third.)

```csharp
var client = new HawksearchClient(
    baseFieldUrl, baseIndexingUrl, baseHierarchyUrl, baseSearchUrl, autocompleteUrl,
    clientGuid, apiKey);
```

After: the engine name and environment. The addresses are worked out for you (vanity hosts such as
`https://yourengine.searchapi-na.hawksearch.com`).

```csharp
var hawk = new HawkSearchClient(new HawkSearchOptions
{
    Engine = "yourengine",
    ClientGuid = clientGuid,
    ApiKey = apiKey,                           // only for indexing, fields and identify
    Environment = HawkSearchEnvironment.Production,
});
```

If your addresses don't follow the vanity pattern, set `SearchUrl`, `IndexingUrl`, `TrackingUrl`,
`RecommendationsUrl` or `DashboardUrl` (the host only, e.g. `https://searchapi-na.hawksearch.com`).

Make one client and reuse it (or register it with `services.AddHawkSearch(...)`). Don't create one per request.

The old `documentSizeLimitInMB`, `batchSizeLimitInMB` and `maxBatchCapacity` arguments are now
`IndexingBatchBytes` (4 MB) and `IndexingBatchSize` (125). The request and response log callbacks are replaced by
`IHttpClientFactory` logging, or your own `HttpClient` with a `DelegatingHandler`.

## 3. Method by method

Every new method is `async`: add `await` and `Async`. Old methods returned `HttpResponseMessage` and left you to check it.
New ones return the data and throw `HawkSearchException` (with `StatusCode` and `ResponseBody`) when HawkSearch
refuses.

| Hawksearch.NET.SDK | HawkSearch.Sdk |
| --- | --- |
| `Search(SearchQuery)` | `Search.SearchAsync(SearchRequest, visitor)` |
| `Autocomplete(AutocompleteQuery)` | `Search.AutocompleteAsync(AutocompleteRequest, visitor)` |
| `GetIndexes()` | `Indexing.GetIndexesAsync()` returns the names |
| `GetCurrentIndex()` | `Indexing.GetCurrentIndexAsync()` returns the name, or null |
| `CreateIndex(fieldDefinitions, suffix)` | `Fields.CreateMissingFieldsAsync(fields)`, then `Indexing.CreateIndexAsync()` returns the new index's name |
| `SetCurrentIndex(name)` | `Indexing.SetCurrentIndexAsync(name)` |
| `UnsetCurrentIndex(name)` | Not included: switch to another index with `SetCurrentIndexAsync` instead |
| `DeleteIndex(name)` | `Indexing.DeleteIndexAsync(name)` (refuses to delete the current index) |
| `AddDocuments(name, List<SubmitDocument<object>>)` | `Indexing.IndexItemsAsync(name, IEnumerable<IndexDocument>)` returns an `IndexingResult` |
| `RemoveDocument(name, id)` / `RemoveDocuments(name, ids)` | `Indexing.DeleteItemsAsync(name, ids)` |
| (none) | `Indexing.UpdateItemsAsync(name, documents)`: change items in the live index |
| `RebuildAll(name)` | `Indexing.RebuildAllAsync(name)` |
| `RebuildIndex()` | Not included (old dashboard call) |
| `UpsertHierarchies(name, hierarchies)` | `Indexing.UpsertHierarchiesAsync(name, hierarchies)` |
| `GetHierarchies(name)` | `Indexing.GetHierarchiesAsync(name)` |
| `DeleteHierarchiesByIds(name, ids)` | `Indexing.DeleteHierarchiesAsync(name, ids)` |
| `DeleteHierarchies(name)` | `Indexing.DeleteAllHierarchiesAsync(name)` |
| `RebuildHierarchies(name)` | `Indexing.RebuildHierarchiesAsync(name)` |
| `GetFields()` / `GetField(name)` | `Fields.GetFieldsAsync()` / `Fields.GetFieldAsync(name)` |
| `CreateFields(fieldDefinitions)` | `Fields.CreateMissingFieldsAsync(fields)` (skips fields that exist) or `Fields.CreateFieldAsync(field)` |
| `Exporter`, `ExportScheduler`, FTP | Removed. Send items with the Indexing API instead of feed files. |
| (none) | `Recommendations.*`, `Tracking.*` (new) |

## 4. Searching

```csharp
// Before
var result = client.Search(new SearchQuery { Keyword = "drill", PageNo = 1, MaxPerPage = 24 });

// After
var result = await hawk.Search.SearchAsync(new SearchRequest { Keyword = "drill", PageNo = 1, MaxPerPage = 24 }, visitor);
```

- `SearchQuery.ClientGuid` is gone: the client sends it.
- **Pass a visitor.** `HawkSearchVisitor` carries the visitor's IP address and User-Agent, which HawkSearch now
  requires on server-side calls, and the visitor and visit ids for personalisation.
- `MaxPerPage` must be one of the engine's page sizes (its pagination set). The old package sent 0 by default, which
  returned no results.
- `BoostAndBury`, `VisibilityRules`, `PersonalizedBoost`, `PopularityBoost` and `ItemPin` were sent as `false` at the
  top level, where the API ignores them. Set them inside `SmartBar` if you need them.
- `FacetSelections` is `Dictionary<string, List<string>>`.
- Results: `result.Results[i].Document` is a `HawkDocument`. Use `GetValue("name")` for one value and
  `GetValues("category")` for all of them.
- `TrackingId` is a `Guid?`. Pass it to `Tracking.SearchAsync` and `Tracking.ClickAsync`.

## 5. Indexing documents

```csharp
// Before
var doc = new SubmitDocument<object>();
doc.IdentityField.Add("id", "123");
doc.Fields.Add(new SubmitField<object> { Name = "title", Values = new List<object> { "Cordless Drill" } });
client.AddDocuments(indexName, new List<SubmitDocument<object>> { doc });

// After
var doc = new IndexDocument()
    .Set("id", "123")
    .Set("title", "Cordless Drill")
    .Set("category", "Tools", "Power Tools");
var result = await hawk.Indexing.IndexItemsAsync(indexName, new[] { doc });
result.ThrowIfFailed();           // stop if HawkSearch rejected any item
```

`IndexItemsAsync` splits large lists into batches (by count and size) and adds up the results. Check
`result.IgnoredFields`: those are fields the engine doesn't have, which HawkSearch dropped without an error.
