# HawkSearch .NET SDK

`HawkSearch.Sdk` is an async .NET client for HawkSearch. It covers search, autocomplete, landing pages,
recommendations, event tracking, indexing and fields. It sends the headers HawkSearch requires on every call and works
out your engine's addresses from its name.

- Targets **.NET Standard 2.0** (.NET Framework 4.6.2+ and older .NET Core) and **.NET 8** (also runs on .NET 9 and 10).
- Uses `HttpClient`, `System.Text.Json` and `Microsoft.Extensions.Http`. No Newtonsoft.Json.
- Every call is `async` and takes a `CancellationToken`.

Documentation: <https://developerdocs.hawksearch.com/docs/net-sdk> (the pages are also in [`docs/`](docs))

## Install

```bash
dotnet add package HawkSearch.Sdk
```

> Not published yet. Until it is, build the package from this repository (`dotnet pack src/HawkSearch.Sdk -c Release`)
> or reference `src/HawkSearch.Sdk/HawkSearch.Sdk.csproj` from your solution.

## Search in five lines

```csharp
using HawkSearch.Sdk;

var hawk = new HawkSearchClient(new HawkSearchOptions
{
    Engine = "yourengine",                 // the engine name in your vanity addresses
    ClientGuid = "your-client-guid",       // from the Workbench, or ask HawkSearch Support
});

var visitor = HawkSearchVisitor.CreateNew(ipAddress: "203.0.113.7", userAgent: "Mozilla/5.0 ...");
var page = await hawk.Search.SearchAsync(new SearchRequest { Keyword = "drill", MaxPerPage = 24 }, visitor);

foreach (var r in page.Results)
    Console.WriteLine($"{r.Document.GetValue("name")}  {r.Document.GetValue("url")}");
```

In ASP.NET Core, register it once and inject `HawkSearchClient`:

```csharp
builder.Services.AddHawkSearch(o => builder.Configuration.GetSection("HawkSearch").Bind(o));
```

```json
"HawkSearch": {
  "Engine": "yourengine",
  "ClientGuid": "your-client-guid",
  "Environment": "Production",
  "ApplicationName": "MyStore"
}
```

## What's in it

| `hawk.` | Does | Needs the API key |
| --- | --- | --- |
| `Search` | `SearchAsync` (keyword, facets, sort, paging, landing pages by `CustomUrl`; Smart Search: concept, unified and image search with `RequestType` / `ImageData`), `AutocompleteAsync`, `InstantEngageAsync` | No |
| `Recommendations` | `GetWidgetItemsAsync`, `GetWidgetAsync` | No |
| `Tracking` | Page load, search, click, add to cart, sale, rate, banner, recommendation and autocomplete clicks (also Instant Engage's trending item and category clicks); `IdentifyAsync` | Only `IdentifyAsync` |
| `Indexing` | `RebuildAsync`: a safe full reindex in one call (new index, checks, switch, switch back on failure). Also every step on its own: indexes, items in batches, updates, deletes, hierarchies | Yes |
| `Fields` | List fields, create fields, `CreateMissingFieldsAsync` | Yes |
| `SmartResponse` | `AskAsync` (an AI answer to a search), `StreamAsync` (the answer as it's written). Needs `HawkSearchOptions.SmartResponse` | No |

Keep the API key on the server. The Client GUID is the engine's public search key.

## Things HawkSearch is strict about

- **Visitor details.** HawkSearch asks for the visitor's IP address (`X-Forwarded-For`) and User-Agent on server-side
  calls. Pass a `HawkSearchVisitor` built from the incoming request. Tracking also needs a `VisitorId` and `VisitId`;
  keep them in cookies.
- **Page sizes.** `MaxPerPage` only accepts the sizes in the engine's pagination set (often 24, 48 and 96). Any other
  number falls back to the default size.
- **Landing pages.** Pass the page's address exactly as it is in the Workbench, trailing slash included
  (`CustomUrl = "/lighting/"`). An address that isn't a landing page still answers `Success = true`, with no results and
  no `Name`: treat that as "not found".
- **Tracking always answers 200.** The tracking service answers 200 even for a wrong Client GUID. Check the events in
  the Workbench.

## Examples

Both run against HawkSearch's public B2B Demo engine (read-only: they search and track, they never index).

| | |
| --- | --- |
| [`examples/ConsoleSample`](examples/ConsoleSample/Program.cs) | Search, a facet, a landing page, autocomplete and a recommendation widget, printed to the console. Ends with commented indexing code. |
| [`examples/WebSample`](examples/WebSample) | ASP.NET Core Razor Pages store search: search box with autocomplete and Instant Engage, Smart Search (Keyword / Concept / Unified switch, image search with the picture shrunk in the browser), Smart Response, the HawkSearch Assistant (AI chat widget), facets, sorting, paging, landing pages, spelling, recommendations and server-side tracking (visitor cookies, click redirects). |

```bash
dotnet run --project examples/ConsoleSample
dotnet run --project examples/WebSample     # then open http://localhost:5162
```

## Build and test

```bash
dotnet build
dotnet test                                   # unit tests: no network
HAWKSEARCH_LIVE=1 dotnet test                 # also read-only tests against the B2B Demo engine
dotnet pack src/HawkSearch.Sdk -c Release     # the NuGet package, in src/HawkSearch.Sdk/bin/Release
```

Needs the .NET 8 SDK or later.

## Moving from `Hawksearch.NET.SDK`

The older package (`Hawksearch.NET.SDK`, class `HawksearchClient`, iDev NuGet feed) is replaced by this one.
[MIGRATING.md](MIGRATING.md) maps each old method to its new one. Changes are listed in [CHANGELOG.md](CHANGELOG.md).
