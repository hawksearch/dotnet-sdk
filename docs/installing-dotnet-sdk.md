# Installing SDK

## 1. Add the package

```bash
dotnet add package HawkSearch.Sdk
```

Or in Visual Studio: right-click the project › **Manage NuGet Packages** › **Browse**, search for `HawkSearch.Sdk` and click **Install**.

> **Not on nuget.org yet.** Until the package is published, build it from the [SDK repository](https://github.com/hawksearch/dotnet-sdk): `dotnet pack src/HawkSearch.Sdk -c Release` creates `HawkSearch.Sdk.1.4.0.nupkg`. Add its folder as a package source (`dotnet nuget add source <folder> -n local`), or reference `src/HawkSearch.Sdk/HawkSearch.Sdk.csproj` from your solution.

The package targets .NET Standard 2.0 and .NET 8, so it works in:

| Project | Works |
| --- | --- |
| .NET 8, 9, 10 (ASP.NET Core, console, worker) | Yes |
| .NET Framework 4.6.2 to 4.8.1 (MVC 5, Web Forms, console) | Yes |
| .NET Framework 4.6.1 or earlier | No |

It brings in `Microsoft.Extensions.Http` and, on .NET Framework, `System.Text.Json`. It doesn't use Newtonsoft.Json.

## 2. Add your engine's settings

In `appsettings.json`:

```json
{
  "HawkSearch": {
    "Engine": "yourengine",
    "ClientGuid": "your-client-guid",
    "Environment": "Production",
    "ApplicationName": "MyStore"
  }
}
```

`Environment` is `Production`, `Test` or `Development`: it picks the right addresses (for example `yourengine.searchapi-na.hawksearch.com` or `yourengine.test.searchapi-na.hawksearch.com`).

Add `"ApiKey"` only in applications that index or manage fields, and keep it out of source control (user secrets, environment variable `HawkSearch__ApiKey`, or a key vault).

## 3. Register the client

ASP.NET Core (`Program.cs`):

```csharp
builder.Services.AddHawkSearch(o => builder.Configuration.GetSection("HawkSearch").Bind(o));
```

This registers one `HawkSearchClient` for the whole application, using `IHttpClientFactory`. Inject it wherever you need it.

Without dependency injection (console apps, .NET Framework), create one client at start-up and keep it:

```csharp
using HawkSearch.Sdk;

static readonly HawkSearchClient Hawk = new HawkSearchClient(new HawkSearchOptions
{
    Engine = "yourengine",
    ClientGuid = "your-client-guid",
});
```

Don't create a client per request.

## 4. Run a first search

```csharp
using HawkSearch.Sdk;
using HawkSearch.Sdk.Search;

var visitor = HawkSearchVisitor.CreateNew(
    ipAddress: HttpContext.Connection.RemoteIpAddress?.ToString(),
    userAgent: Request.Headers.UserAgent.ToString());

var result = await hawk.Search.SearchAsync(new SearchRequest { Keyword = "drill" }, visitor);

Console.WriteLine($"{result.Pagination.NofResults} results");
foreach (var item in result.Results)
    Console.WriteLine(item.Document.GetValue("name"));
```

Field names (`name` above) are your engine's own: look them up in the Workbench under the engine's fields, or print `item.Document.Keys`.

## Try the samples

```bash
git clone https://github.com/hawksearch/dotnet-sdk.git
cd dotnet-sdk
dotnet run --project examples/ConsoleSample
dotnet run --project examples/WebSample      # then open http://localhost:5162
```

Both use HawkSearch's B2B Demo engine and only read from it.
