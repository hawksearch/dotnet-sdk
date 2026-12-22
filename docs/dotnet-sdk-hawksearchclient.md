# HawkSearchClient

`HawkSearchClient` is the one object your code talks to. It groups the APIs by what they do:

| Property | What it does | API key |
| --- | --- | --- |
| `Search` | Search, landing pages, autocomplete | No |
| `Recommendations` | Recommendation widgets | No |
| `Tracking` | Events for reports, recommendations and AI ranking | Only `IdentifyAsync` |
| `Indexing` | Indexes, items, hierarchies | Yes |
| `Fields` | The engine's field list | Yes |
| `SmartResponse` | An AI answer to a search ([Smart Response](dotnet-sdk-smart-response), 1.2.0) | No |

## Creating it

```csharp
var hawk = new HawkSearchClient(new HawkSearchOptions
{
    Engine = "yourengine",
    ClientGuid = "your-client-guid",
    Environment = HawkSearchEnvironment.Production,
});
```

Or register it in ASP.NET Core with `services.AddHawkSearch(o => ...)` (see [Installing SDK](installing-dotnet-sdk)).

The client is thread-safe. Create one and reuse it for the life of the application. You can pass your own `HttpClient` as a second argument: `new HawkSearchClient(options, httpClient)`.

## Options

| Option | Default | What it is |
| --- | --- | --- |
| `Engine` | (required) | The engine name, as in `https://<engine>.searchapi-na.hawksearch.com`. |
| `ClientGuid` | (required) | The engine's Client GUID. Sent on every call as the `X-HawkSearch-ClientGuid` header. |
| `Environment` | `Production` | `Production`, `Test` or `Development`. |
| `Region` | `na` | `na` (North America) or `asia`. |
| `ApiKey` | none | Needed for `Indexing`, `Fields` and `Tracking.IdentifyAsync`. Keep it on the server. |
| `ApplicationName` | none | Your application's name, for example `MyStore/2.1`. Sent as the User-Agent on calls without a visitor (indexing, jobs). |
| `Timeout` | 100 seconds | Per call. Rebuild calls allow 10 minutes. |
| `IndexingBatchSize` | 125 | Most items in one indexing call (HawkSearch's limit is 125). |
| `IndexingBatchBytes` | 4 MB | Largest indexing request. Batches are split to stay under it. |
| `SmartResponse` | none | `AccountId` and `AgentId` of your Smart Response agent (`ApiUrl` and `SearchEndpoint` optional). Needed only for `SmartResponse` (1.2.0). |
| `SearchUrl`, `IndexingUrl`, `TrackingUrl`, `RecommendationsUrl`, `DashboardUrl` | worked out | Set one only if your engine doesn't use the vanity addresses. Give the host, such as `https://searchapi-na.hawksearch.com`. |

The addresses the SDK works out:

| Environment | Search address |
| --- | --- |
| Production | `https://<engine>.searchapi-na.hawksearch.com` |
| Test | `https://<engine>.test.searchapi-na.hawksearch.com` |
| Development | `https://<engine>.dev.searchapi-na.hawksearch.com` |

The others follow the same pattern with `index`, `tracking`, `recs` and `dashboard`.

## The visitor

HawkSearch asks every server-side caller to send the visitor's IP address (`X-Forwarded-For`) and browser (`User-Agent`), so it can tell visitors apart. Search, autocomplete, recommendation and tracking calls take a `HawkSearchVisitor`:

```csharp
var visitor = new HawkSearchVisitor
{
    IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString(),
    UserAgent = Request.Headers.UserAgent.ToString(),
    VisitorId = visitorIdFromCookie,   // Guid, about a year
    VisitId = visitIdFromCookie,       // Guid, one visit (the sample keeps it 4 hours)
};
```

- `VisitorId` and `VisitId` are needed for tracking and for personalisation. Keep them in first-party cookies. The web sample's `VisitorContext.cs` shows one way.
- Behind a load balancer or CDN, call `app.UseForwardedHeaders()` (configured for your proxies) so `RemoteIpAddress` is the visitor's address, not the proxy's.
- Calls without a visitor (indexing, fields) send `ApplicationName` and the SDK version as the User-Agent.

## Errors

| What happened | What you get |
| --- | --- |
| HawkSearch answered with an error (400, 401, 404, 500 …) | `HawkSearchException` with `StatusCode`, `ResponseBody` (HawkSearch's message) and `RequestUri` |
| No answer within `Timeout`, or HawkSearch couldn't be reached | `HawkSearchException` (no status code) |
| You cancelled the `CancellationToken` | `OperationCanceledException` |
| An indexing or fields call without `ApiKey` | `InvalidOperationException` (before anything is sent) |
| A wrong argument (empty index name, `MaxPerPage` of 0) | `ArgumentException` |

On a search page, catch `HawkSearchException` and show a "search is unavailable" message. Tracking calls should never break a page: catch and log their errors (the web sample's `Track` helper does this).

## Logging

The SDK has no logging of its own. With `AddHawkSearch`, ASP.NET Core already logs each HawkSearch request and its status under the `System.Net.Http.HttpClient.HawkSearch` category. To see request bodies, add a `DelegatingHandler`:

```csharp
builder.Services.AddHawkSearch(o => ...).AddHttpMessageHandler<MyLoggingHandler>();
```

Never log the `X-HawkSearch-ApiKey` header.
