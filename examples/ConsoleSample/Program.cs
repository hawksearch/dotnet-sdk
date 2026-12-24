// HawkSearch .NET SDK: console sample.
// Read-only calls to HawkSearch's public B2B Demo engine: search, a facet filter, a landing page, autocomplete, a
// recommendation widget, Smart Response and Smart Search. Run: dotnet run --project examples/ConsoleSample -- [keyword]
// Image search by a picture: set HAWKSEARCH_IMAGE to the path of a JPEG, PNG or WebP file.
using HawkSearch.Sdk;
using HawkSearch.Sdk.Search;
using HawkSearch.Sdk.SmartResponse;

var hs = new HawkSearchClient(new HawkSearchOptions
{
    Engine = "b2bdemosite",                          // first part of the vanity hosts
    ClientGuid = "245df0f1809f40058410e18cd04287c6", // Workbench: Admin › Account Info › Setup Info
    ApplicationName = "HawkSearch-ConsoleSample/1.0",
    // Smart Response: the engine's client group ID and its Smart Response agent
    SmartResponse = new SmartResponseOptions { AccountId = "e3662", AgentId = "00216b57512d4c1390f7fe51ec226241" },
});

// A console app has no site visitor. On a website, pass the visitor's IP address and browser User-Agent
// (HawkSearch requires them) plus visitor/visit ids kept in cookies: see examples/WebSample.
var visitor = HawkSearchVisitor.CreateNew(ipAddress: null, userAgent: null);

var keyword = args.Length > 0 ? string.Join(' ', args) : "lighting";

// 1. Search
var result = await hs.Search.SearchAsync(new SearchRequest { Keyword = keyword }, visitor);
Console.WriteLine($"\"{keyword}\": {result.Pagination.NofResults:N0} results, page {result.Pagination.CurrentPage} of {result.Pagination.NofPages}");
if (result.AdjustedKeyword != null) Console.WriteLine($"  (searched for \"{result.AdjustedKeyword}\" instead)");
foreach (var r in result.Results.Take(5))
    Console.WriteLine($"  {r.Document.GetValue("name")}  ${r.Document.GetValue("price")}");

// 2. Facets: pick the first value of the first facet and filter on it
var facet = result.Facets.FirstOrDefault(f => f.Values.Count > 0);
if (facet != null)
{
    var value = facet.Values[0];
    var filtered = await hs.Search.SearchAsync(new SearchRequest
    {
        Keyword = keyword,
        FacetSelections = new() { [facet.SelectionKey] = new() { value.Value! } },
    }, visitor);
    Console.WriteLine($"\n{facet.Name} = {value.Label}: {filtered.Pagination.NofResults:N0} results (facet said {value.Count})");
}

// 3. A landing page (custom URL set in the Workbench; keep the slashes)
var landing = await hs.Search.SearchAsync(new SearchRequest { CustomUrl = "/lighting/" }, visitor);
Console.WriteLine($"\nLanding page /lighting/: \"{landing.PageHeading}\", {landing.Pagination.NofResults:N0} items");

// 4. Autocomplete
var ac = await hs.Search.AutocompleteAsync("dri", visitor);
Console.WriteLine($"\nAutocomplete \"dri\": {ac.ProductCount} products");
foreach (var p in ac.Products) Console.WriteLine($"  {p.Title}  ->  {p.Link}");
foreach (var p in ac.Popular) Console.WriteLine($"  popular: {p.Keyword}");

// 5. Recommendations
var widget = await hs.Recommendations.GetWidgetAsync(Guid.Parse("425ffd7a-dca4-4f80-a2bd-5faa8410c75f"), visitor: visitor);
Console.WriteLine($"\nRecommendations \"{widget?.Title}\": {widget?.Items.Count} items");
foreach (var item in widget?.Items.Take(3) ?? Enumerable.Empty<HawkSearch.Sdk.Recommendations.RecommendationItem>())
    Console.WriteLine($"  #{item.ItemIndex} {item.GetField("name") ?? item.Id}  ${item.Price}");

// 6. Smart Response: an AI answer to a search (takes a few seconds)
SmartResponseAnswer answer = await hs.SmartResponse.AskAsync("breaker for a 200 amp panel");

Console.WriteLine($"\nSmart Response \"breaker for a 200 amp panel\":\n{answer.Recommendation}");
foreach (SmartResponseItem item in answer.Results)  // the items the answer is about
{
    Console.WriteLine($"  {item.GetField("name")}  {item.GetField("url")}  ({item.Reason})");
}

// 7. Smart Response for the search the visitor sees: with a facet selected, the answer only uses matching items
var search = new SearchRequest
{
    Keyword = "breaker",
    FacetSelections = new() { ["manufacturer_name"] = new() { "Murray" } },
};
SmartResponseAnswer murray = await hs.SmartResponse.AskAsync("breaker", search);   // a Murray breaker

Console.WriteLine($"\nSmart Response \"breaker\", manufacturer Murray:\n{murray.Recommendation}");
foreach (SmartResponseItem item in murray.Results) Console.WriteLine($"  {item.GetField("name")}  ({item.GetField("manufacturer_name")})");

// 8. Smart Search: concept search finds items by meaning, where the keywords alone find almost nothing
const string question = "something to light a parking lot at night";
var byKeyword = await hs.Search.SearchAsync(new SearchRequest { Keyword = question }, visitor);
var byConcept = await hs.Search.SearchAsync(new SearchRequest { Keyword = question, RequestType = RequestTypes.ConceptSearch }, visitor);

Console.WriteLine($"\n\"{question}\": {byKeyword.Pagination.NofResults} keyword results, {byConcept.Pagination.NofResults} concept results");
foreach (var r in byConcept.Results.Take(3)) Console.WriteLine($"  {r.Document.GetValue("name")}");

// 9. Image search: by a description of the picture, or by the picture itself
var described = await hs.Search.SearchAsync(new SearchRequest { Keyword = "cordless drill", RequestType = RequestTypes.ImageSearch }, visitor);
Console.WriteLine($"\nImage search \"cordless drill\": {described.Pagination.NofResults} results");
foreach (var r in described.Results.Take(3)) Console.WriteLine($"  {r.Document.GetValue("name")}");

var picturePath = Environment.GetEnvironmentVariable("HAWKSEARCH_IMAGE");
if (File.Exists(picturePath))
{
    // Keep pictures small (HawkSearch fails above about 3.5 MB of base64): on a website, shrink them in the browser
    var contentType = Path.GetExtension(picturePath).ToLowerInvariant() switch { ".png" => "image/png", ".webp" => "image/webp", _ => "image/jpeg" };
    var byPicture = await hs.Search.SearchAsync(new SearchRequest
    {
        RequestType = RequestTypes.ImageSearch,
        ImageData = SearchRequest.ToImageData(File.ReadAllBytes(picturePath), contentType),
    }, visitor);
    Console.WriteLine($"\nImage search {Path.GetFileName(picturePath)}: {byPicture.Pagination.NofResults} results");
    foreach (var r in byPicture.Results.Take(3)) Console.WriteLine($"  {r.Document.GetValue("name")}");
}

// Indexing needs the engine's API key and changes the engine, so it isn't run here. A safe full reindex (see the docs):
//   var hawk = new HawkSearchClient(new HawkSearchOptions { Engine = "...", ClientGuid = "...", ApiKey = key });
//   await hawk.Fields.CreateMissingFieldsAsync(fields);
//   var result = await hawk.Indexing.RebuildAsync(documents, new RebuildOptions { MinimumItems = 1000 });
//   // search switches to the new index only after every check passed; on failure it throws RebuildException
