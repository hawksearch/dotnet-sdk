# .NET SDK

The HawkSearch .NET SDK (`HawkSearch.Sdk`) is a C# client for HawkSearch's APIs. Use it to build search on the server: an ASP.NET Core or MVC site, a back-office tool, or a job that sends your catalogue to HawkSearch. It covers search, autocomplete, landing pages, recommendations, event tracking, indexing and fields.

**Working examples:** the [SDK repository](https://github.com/hawksearch/dotnet-sdk) has two runnable samples on HawkSearch's B2B Demo engine: a console app and an ASP.NET Core search page with facets, landing pages, autocomplete with Instant Engage, Smart Search, Smart Response, recommendations, tracking and the HawkSearch Assistant. The code on these pages comes from them.

## Which page to read

| You want to… | Read |
| --- | --- |
| Install the SDK and run a first search | [Installing SDK](installing-dotnet-sdk) |
| Look up a setting, or see how the client handles errors | [HawkSearchClient](dotnet-sdk-hawksearchclient) |
| Build a search page: facets, sorting, paging, landing pages, autocomplete, recommendations | [Searching operations](dotnet-sdk-searching-operations) |
| Send page-load, search, click, add-to-cart and sale events | [Tracking](dotnet-sdk-tracking) |
| Show trending products and popular searches before the visitor types | [Instant Engage](dotnet-sdk-instant-engage) |
| Add the HawkSearch Assistant (AI chat) to your pages | [Assistant](dotnet-sdk-assistant) |
| Show an AI answer to the visitor's search above the results | [Smart Response](dotnet-sdk-smart-response) |
| Search by meaning (concept), keyword and concept together (unified), or by a picture (image search) | [Smart Search](dotnet-sdk-smart-search) |
| Send your products and content to HawkSearch | [Indexing operations](dotnet-sdk-indexing-operations) |
| Move from `Hawksearch.NET.SDK` or its Exporter | [Working with Export API](dotnet-sdk-working-with-export-api) and [Versions and changes](dotnet-sdk-release-notes) |

## What you need before you start

- The engine's **name** (as in its vanity addresses, such as `https://<engine>.searchapi-na.hawksearch.com`) and its **Client GUID**. Both are in the Workbench, or ask HawkSearch Support.
- For indexing and fields: the engine's **API key**. Keep it on the server, in configuration or a secret store, never in browser code.
- .NET 8 or later, or .NET Framework 4.6.2 or later.

## Good to know

- Every call is asynchronous (`await hawk.Search.SearchAsync(...)`).
- HawkSearch asks server-side callers for the visitor's IP address and browser (User-Agent). The SDK sends them when you pass a `HawkSearchVisitor`, as the examples show.
- If you render search in the browser instead, the [React SDK](react-sdk) and [Vue SDK](vue-sdk) talk to HawkSearch directly. This SDK suits server-rendered pages and back-end jobs.
- Version 1.0 (December 2026) replaces the older `Hawksearch.NET.SDK` package (class `HawksearchClient`, iDev NuGet feed). [Versions and changes](dotnet-sdk-release-notes) says what moved where.
