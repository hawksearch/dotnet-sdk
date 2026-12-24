using System.Net;
using System.Text;
using System.Text.Json;
using HawkSearch.Sdk.Fields;
using HawkSearch.Sdk.Indexing;
using HawkSearch.Sdk.Search;
using HawkSearch.Sdk.Tracking;
using Microsoft.Extensions.DependencyInjection;

namespace HawkSearch.Sdk.Tests;

public class OptionsTests
{
    [Theory]
    [InlineData(HawkSearchEnvironment.Production, "searchapi", "https://shop.searchapi-na.hawksearch.com/")]
    [InlineData(HawkSearchEnvironment.Test, "index", "https://shop.test.index-na.hawksearch.com/")]
    [InlineData(HawkSearchEnvironment.Development, "tracking", "https://shop.dev.tracking-na.hawksearch.com/")]
    public void Builds_vanity_hosts(HawkSearchEnvironment env, string service, string expected)
    {
        var o = new HawkSearchOptions { Engine = "Shop", ClientGuid = "x", Environment = env };
        Assert.Equal(expected, o.HostFor(service).ToString());
    }

    [Fact]
    public void Region_and_override()
    {
        var o = new HawkSearchOptions { Engine = "shop", ClientGuid = "x", Region = "asia", SearchUrl = new Uri("https://proxy.example.com/hs/") };
        Assert.Equal("https://shop.recs-asia.hawksearch.com/", o.HostFor("recs").ToString());
        Assert.Equal("https://proxy.example.com/hs/", o.HostFor("searchapi").ToString());
    }

    [Fact]
    public void Client_guid_is_required()
        => Assert.Throws<InvalidOperationException>(() => new HawkSearchClient(new HawkSearchOptions { Engine = "shop" }));
}

public class SearchTests
{
    [Fact]
    public async Task Search_sends_required_headers_and_leaves_unset_options_out()
    {
        var h = new FakeHandler(FakeHandler.Sample("search.json"));
        var client = FakeHandler.Client(h);
        var visitor = new HawkSearchVisitor { IpAddress = "203.0.113.45", UserAgent = "Mozilla/5.0 Test", VisitorId = Guid.Parse("11111111-1111-4111-8111-111111111111"), VisitId = Guid.Parse("22222222-2222-4222-8222-222222222222") };

        var r = await client.Search.SearchAsync(new SearchRequest { Keyword = "drill", MaxPerPage = 12 }, visitor);

        var (req, body) = h.Requests.Single();
        Assert.Equal("https://demoengine.searchapi-na.hawksearch.com/api/v2/search", req.RequestUri!.ToString());
        Assert.Equal("00000000000000000000000000000abc", FakeHandler.Header(req, "X-HawkSearch-ClientGuid"));
        Assert.Equal("203.0.113.45", FakeHandler.Header(req, "X-Forwarded-For"));
        Assert.Equal("Mozilla/5.0 Test", FakeHandler.Header(req, "User-Agent"));
        Assert.Equal("", FakeHandler.Header(req, "X-HawkSearch-ApiKey"));
        using var json = JsonDocument.Parse(body);
        var root = json.RootElement;
        Assert.Equal("drill", root.GetProperty("Keyword").GetString());
        Assert.Equal(12, root.GetProperty("MaxPerPage").GetInt32());
        Assert.Equal("00000000000000000000000000000abc", root.GetProperty("ClientGuid").GetString());
        Assert.Equal("11111111-1111-4111-8111-111111111111", root.GetProperty("ClientData").GetProperty("VisitorId").GetString());
        // The old SDK sent BoostAndBury/VisibilityRules/ItemPin = false and MaxPerPage = 0 on every search.
        Assert.False(root.TryGetProperty("SmartBar", out _));
        Assert.False(root.TryGetProperty("BoostAndBury", out _));
        Assert.False(root.TryGetProperty("PageNo", out _));

        Assert.True(r.Success);
        Assert.Equal(8, r.Pagination.NofResults);
        Assert.Equal(8, r.Results.Count); // sample asked for 2: not in the pagination set, so the default page came back
        Assert.Equal("Rab PS4-11-25D2 11 Gauge Steel Drilled Pole 4-Inch x 25-ft Bronze", r.Results[0].Document.GetValue("name"));
        Assert.Equal("Products", r.Results[0].Document.GetValue("TAB"));
        Assert.Equal("119975", r.Results[0].DocId);
        Assert.NotNull(r.TrackingId);
        Assert.Equal("manufacturer_name", r.Facets[0].Field);
        Assert.Equal("manufacturer_name", r.Facets[0].SelectionKey);
        Assert.Contains(r.Facets[0].Values, v => v.Label == "Milwaukee Tool" && v.Count == 7);
        Assert.Equal("score", r.Sorting.Items.Single().Value);
        Assert.Null(r.Redirect.Location);
        Assert.NotNull(r.Extra); // unmodelled properties kept (ChildPagination, QueryUsedAllKeywords, …)
    }

    [Fact]
    public async Task Server_user_agent_without_visitor()
    {
        var h = new FakeHandler(FakeHandler.Sample("search.json"));
        await FakeHandler.Client(h, o => o.ApplicationName = "OutdoorDemo/2.1").Search.SearchAsync("drill");
        Assert.StartsWith("OutdoorDemo/2.1 HawkSearch.Sdk/", FakeHandler.Header(h.Requests[0].Request, "User-Agent"));
        Assert.Equal("", FakeHandler.Header(h.Requests[0].Request, "X-Forwarded-For"));
    }

    [Fact]
    public async Task Callers_request_is_not_changed()
    {
        var h = new FakeHandler(FakeHandler.Sample("search.json"));
        var request = new SearchRequest { Keyword = "drill" };
        await FakeHandler.Client(h).Search.SearchAsync(request, HawkSearchVisitor.CreateNew("203.0.113.9", "UA"));
        Assert.Null(request.ClientData);
    }

    [Fact]
    public async Task Landing_page_and_spelling_fields()
    {
        var landing = await FakeHandler.Client(new FakeHandler(FakeHandler.Sample("landing.json"))).Search.SearchAsync(new SearchRequest { CustomUrl = "/lighting/" });
        Assert.Equal("Lighting", landing.PageHeading);
        Assert.Equal("Find a wide selection of Lighting", landing.MetaDescription);
        var spell = await FakeHandler.Client(new FakeHandler(FakeHandler.Sample("spell.json"))).Search.SearchAsync("drll");
        Assert.Equal("drill", spell.AdjustedKeyword);
        Assert.Equal(new[] { "drop", "dual" }, spell.DidYouMean);
    }

    [Fact]
    public async Task Errors_carry_status_and_body()
    {
        var h = new FakeHandler("{\"Message\":\"Invalid ClientGuid\"}", HttpStatusCode.BadRequest);
        var e = await Assert.ThrowsAsync<HawkSearchException>(() => FakeHandler.Client(h).Search.SearchAsync("x"));
        Assert.Equal(HttpStatusCode.BadRequest, e.StatusCode);
        Assert.Contains("Invalid ClientGuid", e.ResponseBody);
    }

    [Fact]
    public async Task Rejects_page_size_zero()
        => await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => FakeHandler.Client(new FakeHandler()).Search.SearchAsync(new SearchRequest { MaxPerPage = 0 }));

    [Fact]
    public void Document_values()
    {
        var doc = JsonSerializer.Deserialize<HawkDocument>("{\"name\":[\"A\",\"B\"],\"price\":[\"7.75\"],\"single\":\"x\",\"n\":[3],\"empty\":[]}")!;
        Assert.Equal("A", doc.GetValue("Name"));
        Assert.Equal(new[] { "A", "B" }, doc.GetValues("name"));
        Assert.Equal("x", doc.GetValue("single"));
        Assert.Equal("3", doc.GetValue("n"));
        Assert.Null(doc.GetValue("empty"));
        Assert.Null(doc.GetValue("missing"));
    }
}

public class AutocompleteTests
{
    [Fact]
    public async Task Reads_thumb_objects_links_and_popular_keywords()
    {
        var h = new FakeHandler(FakeHandler.Sample("ac.json"));
        var r = await FakeHandler.Client(h).Search.AutocompleteAsync("dri");
        using (var body = JsonDocument.Parse(h.Requests[0].Body))
            Assert.True(body.RootElement.GetProperty("DisplayFullResponse").GetBoolean());
        Assert.Equal("https://demoengine.searchapi-na.hawksearch.com/api/v2/autocomplete", h.Requests[0].Request.RequestUri!.ToString());
        var p = r.Products[0];
        Assert.StartsWith("https://", p.Thumb!.Url);
        Assert.Equal("", p.Url);
        Assert.StartsWith("https://hawk-demo.com/", p.Link); // falls back to the document's url
        Assert.Equal("dry bag", r.Popular[0].Keyword);
    }

    [Fact]
    public void Thumb_as_html_string()
    {
        var item = JsonSerializer.Deserialize<AutocompleteItem>("{\"ProductName\":\"<b>Dri</b>ll &amp; bit\",\"Thumb\":\"<img src='https://img.example.com/a.jpg' alt='Drill'>\"}")!;
        Assert.Equal("https://img.example.com/a.jpg", item.Thumb!.Url);
        Assert.Equal("Drill", item.Thumb.AltText);
        Assert.Equal("Drill & bit", item.Title);
    }

    [Fact]
    public async Task Instant_engage_reads_trending_products_and_their_ids()
    {
        var h = new FakeHandler(FakeHandler.Sample("autocomplete-instant-engage.json"));
        var r = await FakeHandler.Client(h).Search.InstantEngageAsync();
        using (var body = JsonDocument.Parse(h.Requests[0].Body))
            Assert.Equal("", body.RootElement.GetProperty("Keyword").GetString());
        Assert.True(r.IsInstantEngage);
        Assert.Equal(0, r.Count);
        Assert.All(r.Products, p => Assert.True(p.IsRecommended));
        Assert.Equal("126429", r.Products[0].GetItemId()); // no DocId in autocomplete: falls back to "key"
        Assert.Equal("breaker", r.Popular[0].Keyword);
    }

    [Fact]
    public async Task Typed_suggestions_are_not_instant_engage()
    {
        var r = await FakeHandler.Client(new FakeHandler(FakeHandler.Sample("ac.json"))).Search.AutocompleteAsync("dri");
        Assert.False(r.IsInstantEngage);
    }

    [Fact]
    public void Popular_without_raw_value_uses_label_text()
        => Assert.Equal("light", new AutocompletePopular { Value = "<b>light</b>" }.Keyword);
}

public class RecommendationsTests
{
    [Fact]
    public async Task Widget_items()
    {
        var h = new FakeHandler(FakeHandler.Sample("recs.json"));
        var visitor = HawkSearchVisitor.CreateNew("203.0.113.1", "UA");
        var widget = await FakeHandler.Client(h).Recommendations.GetWidgetAsync(Guid.Parse("425ffd7a-dca4-4f80-a2bd-5faa8410c75f"), "12597", visitor);

        var (req, body) = h.Requests.Single();
        Assert.Equal("https://demoengine.recs-na.hawksearch.com/api/recommendation/v2/getwidgetitems", req.RequestUri!.ToString());
        using var json = JsonDocument.Parse(body);
        Assert.Equal("00000000000000000000000000000abc", json.RootElement.GetProperty("clientGuid").GetString());
        Assert.False(json.RootElement.TryGetProperty("ClientGuid", out _));
        Assert.Equal(visitor.VisitorId.ToString(), json.RootElement.GetProperty("visitorId").GetString());
        Assert.Equal("425ffd7a-dca4-4f80-a2bd-5faa8410c75f", json.RootElement.GetProperty("widgetUids")[0].GetProperty("widgetGuid").GetString());
        Assert.Equal("12597", json.RootElement.GetProperty("uniqueId").GetString());

        Assert.NotNull(widget);
        Assert.Equal("Philips Lighting", widget!.Title);
        Assert.Equal(8, widget.Items.Count);
        Assert.Equal(1, widget.Items[0].ItemIndex);
        Assert.StartsWith("https://hawk-demo.com/", widget.Items[0].Url);
    }
}

public class TrackingTests
{
    private static readonly HawkSearchVisitor Visitor = new()
    {
        IpAddress = "203.0.113.45",
        UserAgent = "Mozilla/5.0 Test",
        VisitorId = Guid.Parse("11111111-1111-4111-8111-111111111111"),
        VisitId = Guid.Parse("22222222-2222-4222-8222-222222222222"),
    };

    private static (JsonElement Envelope, JsonElement Data) Decode(string body)
    {
        var env = JsonDocument.Parse(body).RootElement;
        var data = JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(env.GetProperty("EventData").GetString()!))).RootElement;
        return (env, data);
    }

    [Fact]
    public async Task Search_event()
    {
        var h = new FakeHandler("");
        var trackingId = Guid.NewGuid();
        var queryId = Guid.NewGuid();
        await FakeHandler.Client(h).Tracking.SearchAsync(Visitor, trackingId, queryId, SearchType.Initial, new PageInfo { RequestPath = "/search", QueryString = "q=drill" });
        var (req, body) = h.Requests.Single();
        Assert.Equal("https://demoengine.tracking-na.hawksearch.com/api/trackevent", req.RequestUri!.ToString());
        Assert.Equal("203.0.113.45", FakeHandler.Header(req, "X-Forwarded-For"));
        var (env, data) = Decode(body);
        Assert.Equal(2, env.GetProperty("EventType").GetInt32());
        Assert.Equal("11111111-1111-4111-8111-111111111111", env.GetProperty("VisitorId").GetString());
        Assert.Equal("22222222-2222-4222-8222-222222222222", env.GetProperty("VisitId").GetString());
        Assert.Equal(trackingId.ToString(), data.GetProperty("TrackingId").GetString());
        Assert.Equal(queryId.ToString(), data.GetProperty("QueryId").GetString());
        Assert.Equal(1, data.GetProperty("TypeId").GetInt32());
        Assert.Equal("/search", data.GetProperty("RequestPath").GetString());
    }

    [Fact]
    public async Task Click_page_load_cart_sale_rate_recommendation_and_autocomplete_events()
    {
        var h = new FakeHandler("");
        var t = FakeHandler.Client(h).Tracking;
        var tid = Guid.NewGuid();
        await t.ClickAsync(Visitor, tid, "119975", 17, "https://hawk-demo.com/p/1");
        await t.PageLoadAsync(Visitor, PageType.Item, "119975", new PageInfo { RequestPath = "/p/1" });
        await t.AddToCartAsync(Visitor, new CartItem { UniqueId = "119975", Price = 7.75m, Quantity = 2 });
        await t.AddToCartMultipleAsync(Visitor, new[] { new CartItem { UniqueId = "a", Price = 1 }, new CartItem { UniqueId = "b", Price = 2 } });
        await t.SaleAsync(Visitor, "SAMPLE-1001", new[] { new SaleItem { UniqueId = "119975", ItemPrice = 7.75m, Quantity = 2 } }, 15.5m, 15.5m, 0m, "USD");
        await t.RateAsync(Visitor, "119975", 4);
        await t.RecommendationClickAsync(Visitor, Guid.Parse("425ffd7a-dca4-4f80-a2bd-5faa8410c75f"), "12597", "6f504218-740c-4cf0-a0f6-08461368068e", 1);
        await t.AutocompleteClickAsync(Visitor, "dri", SuggestType.TopProductMatches, "Drill", "https://hawk-demo.com/p/1");

        var events = h.Requests.Select(r => Decode(r.Body)).ToList();
        Assert.Equal(new[] { 3, 1, 4, 14, 6, 5, 10, 11 }, events.Select(e => e.Envelope.GetProperty("EventType").GetInt32()));
        Assert.Equal(17, events[0].Data.GetProperty("ElementNo").GetInt32());
        Assert.Equal(1, events[1].Data.GetProperty("PageTypeId").GetInt32());
        Assert.Equal("119975", events[1].Data.GetProperty("UniqueId").GetString());
        Assert.Equal(7.75m, events[2].Data.GetProperty("Price").GetDecimal());
        Assert.Equal("USD", events[2].Data.GetProperty("Currency").GetString());
        Assert.Equal(2, events[3].Data.GetProperty("ItemsList").GetArrayLength());
        Assert.Equal("SAMPLE-1001", events[4].Data.GetProperty("OrderNo").GetString());
        Assert.Equal(7.75m, events[4].Data.GetProperty("ItemList")[0].GetProperty("ItemPrice").GetDecimal());
        Assert.Equal(4, events[5].Data.GetProperty("Value").GetDecimal());
        Assert.Equal("6f504218-740c-4cf0-a0f6-08461368068e", events[6].Data.GetProperty("RequestId").GetString());
        Assert.Equal(3, events[7].Data.GetProperty("SuggestType").GetInt32());
        Assert.False(events[1].Data.TryGetProperty("Nothing", out _));
    }

    [Fact]
    public async Task Instant_engage_click_events()
    {
        var h = new FakeHandler("");
        var t = FakeHandler.Client(h).Tracking;
        await t.AutocompleteTrendingItemClickAsync(Visitor, "126429", "https://hawk-demo.com/p/1");
        await t.AutocompleteTrendingCategoryClickAsync(Visitor, "category", "Lighting", "https://example.com/search?category=Lighting");
        var events = h.Requests.Select(r => Decode(r.Body)).ToList();
        Assert.Equal(new[] { 18, 17 }, events.Select(e => e.Envelope.GetProperty("EventType").GetInt32()));
        Assert.Equal("126429", events[0].Data.GetProperty("ItemId").GetString());
        Assert.Equal("Lighting", events[1].Data.GetProperty("Value").GetString());
        Assert.Equal("category", events[1].Data.GetProperty("Field").GetString());
    }

    [Fact]
    public async Task Events_the_tracking_api_would_reject_are_refused()
    {
        var t = FakeHandler.Client(new FakeHandler("")).Tracking;
        await Assert.ThrowsAsync<ArgumentException>(() => t.AutocompleteClickAsync(Visitor, "", SuggestType.PopularSearches, "breaker", "/search?q=breaker"));
        await Assert.ThrowsAsync<ArgumentException>(() => t.AutocompleteTrendingItemClickAsync(Visitor, "", "https://hawk-demo.com/p/1"));
    }

    [Fact]
    public async Task Needs_visitor_ids()
    {
        var t = FakeHandler.Client(new FakeHandler("")).Tracking;
        await Assert.ThrowsAsync<ArgumentException>(() => t.PageLoadAsync(new HawkSearchVisitor(), PageType.Other));
        await Assert.ThrowsAsync<ArgumentException>(() => t.PageLoadAsync(Visitor, PageType.Item));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => t.RateAsync(Visitor, "1", 6));
    }

    [Fact]
    public async Task Identify_needs_the_api_key()
    {
        var h = new FakeHandler("");
        await Assert.ThrowsAsync<InvalidOperationException>(() => FakeHandler.Client(h).Tracking.IdentifyAsync(Visitor, "customer-1"));
        await FakeHandler.Client(h, o => o.ApiKey = "secret").Tracking.IdentifyAsync(Visitor, "customer-1");
        var (req, body) = h.Requests.Single();
        Assert.Equal(HttpMethod.Put, req.Method);
        Assert.Equal("secret", FakeHandler.Header(req, "X-HawkSearch-ApiKey"));
        Assert.Contains("\"userId\":\"customer-1\"", body);
    }
}

public class IndexingTests
{
    [Fact]
    public async Task Index_items_in_batches_and_reports_ignored_fields()
    {
        var h = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"Summary\":{\"Succeeded\":2,\"Warnings\":1,\"Failed\":0},\"Items\":[{\"Status\":\"Warning\",\"IgnoredFields\":\"{\\\"colour\\\":\\\"x\\\"}\"}]}"),
        });
        var client = FakeHandler.Client(h, o => { o.ApiKey = "secret"; o.IndexingBatchSize = 3; });
        var docs = Enumerable.Range(1, 7).Select(i => new IndexDocument().Set("id", i.ToString()).Set("name", $"Item {i}", null, "")).ToList();

        var r = await client.Indexing.IndexItemsAsync("demoengine.20261219", docs);

        Assert.Equal(3, h.Requests.Count);
        Assert.Equal(3, r.Batches);
        Assert.Equal(9, r.Stored);
        Assert.Contains("colour", r.IgnoredFields);
        var (req, body) = h.Requests[0];
        Assert.Equal("https://demoengine.index-na.hawksearch.com/api/v2/indexing/index-items", req.RequestUri!.ToString());
        Assert.Equal("secret", FakeHandler.Header(req, "X-HawkSearch-ApiKey"));
        Assert.StartsWith("HawkSearch.Sdk/", FakeHandler.Header(req, "User-Agent"));
        using var json = JsonDocument.Parse(body);
        Assert.Equal("demoengine.20261219", json.RootElement.GetProperty("IndexName").GetString());
        Assert.Equal(3, json.RootElement.GetProperty("Items").GetArrayLength());
        Assert.Equal(1, json.RootElement.GetProperty("Items")[0].GetProperty("name").GetArrayLength()); // null and "" dropped
    }

    [Fact]
    public async Task Failed_items_are_counted_and_can_throw()
    {
        var h = new FakeHandler("{\"Summary\":{\"Succeeded\":0,\"Failed\":1},\"Items\":[{\"Status\":\"Failed\",\"Message\":\"bad id\"}]}");
        var r = await FakeHandler.Client(h, o => o.ApiKey = "k").Indexing.IndexItemsAsync("i", new[] { new IndexDocument().Set("id", "1") });
        Assert.Equal(1, r.Failed);
        Assert.Contains("bad id", r.Errors[0]);
        Assert.Throws<HawkSearchException>(() => r.ThrowIfFailed());
    }

    [Fact]
    public async Task Batches_split_by_size()
    {
        var client = FakeHandler.Client(new FakeHandler(), o => { o.ApiKey = "k"; o.IndexingBatchBytes = 2048; });
        var big = new string('x', 700);
        var batches = client.Indexing.Batches(Enumerable.Range(1, 5).Select(i => new IndexDocument().Set("id", i.ToString()).Set("text", big))).ToList();
        Assert.True(batches.Count >= 3);
        Assert.Equal(5, batches.Sum(b => b.Count));
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Needs_api_key()
        => await Assert.ThrowsAsync<InvalidOperationException>(() => FakeHandler.Client(new FakeHandler()).Indexing.CreateIndexAsync());

    [Fact]
    public async Task New_engine_has_no_indexes_and_current_index_is_protected()
    {
        var h = new FakeHandler(r => r.RequestUri!.AbsolutePath switch
        {
            "/api/v2/indexing/" => new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent("{\"Message\":\"There are no indices.\"}") },
            "/api/v2/indexing/current" => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"IndexName\":\"live\"}") },
            _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("") },
        });
        var ix = FakeHandler.Client(h, o => o.ApiKey = "k").Indexing;
        Assert.Empty(await ix.GetIndexesAsync());
        Assert.Equal("live", await ix.GetCurrentIndexAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => ix.DeleteIndexAsync("live"));
    }

    [Fact]
    public async Task Hierarchies_in_batches_of_125()
    {
        var h = new FakeHandler("");
        var hs = Enumerable.Range(1, 300).Select(i => new Hierarchy { HierarchyId = i.ToString(), Name = $"C{i}", ParentHierarchyId = "0" });
        await FakeHandler.Client(h, o => o.ApiKey = "k").Indexing.UpsertHierarchiesAsync("i", hs);
        Assert.Equal(3, h.Requests.Count);
        Assert.EndsWith("/api/hierarchy/upsert", h.Requests[0].Request.RequestUri!.ToString());
        using var json = JsonDocument.Parse(h.Requests[0].Body);
        Assert.Equal(125, json.RootElement.GetProperty("Hierarchies").GetArrayLength());
    }

    [Fact]
    public async Task Hierarchy_deletes()
    {
        var h = new FakeHandler("");
        var client = FakeHandler.Client(h, o => o.ApiKey = "k");
        await client.Indexing.DeleteHierarchiesAsync("i", new[] { "1", "2", "2", "" });
        await client.Indexing.DeleteAllHierarchiesAsync("i");
        Assert.EndsWith("/api/hierarchy/delete-items", h.Requests[0].Request.RequestUri!.ToString());
        using var json = JsonDocument.Parse(h.Requests[0].Body);
        Assert.Equal(2, json.RootElement.GetProperty("Ids").GetArrayLength());
        Assert.EndsWith("/api/hierarchy/delete-all", h.Requests[1].Request.RequestUri!.ToString());
    }
}

public class FieldsTests
{
    [Fact]
    public async Task Creates_only_missing_fields()
    {
        var h = new FakeHandler(r => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(r.Method == HttpMethod.Get ? "[{\"FieldId\":1,\"Name\":\"id\",\"IsPrimaryKey\":true},{\"FieldId\":2,\"Name\":\"name\"}]" : "{\"FieldId\":3,\"Name\":\"brand\"}"),
        });
        var created = await FakeHandler.Client(h, o => o.ApiKey = "k").Fields.CreateMissingFieldsAsync(new[] { Field.Create("name"), Field.Create("brand", "Brand", searchable: true) });
        Assert.Equal(new[] { "brand" }, created);
        var post = h.Requests.Single(r => r.Request.Method == HttpMethod.Post);
        Assert.Equal("https://demoengine.dashboard-na.hawksearch.com/api/v11/Field", post.Request.RequestUri!.ToString());
        using var json = JsonDocument.Parse(post.Body);
        Assert.True(json.RootElement.GetProperty("IsQuery").GetBoolean());
        Assert.Equal(1, json.RootElement.GetProperty("Iterations")[0].GetInt32());
        Assert.False(json.RootElement.TryGetProperty("IsChild", out _));
    }
}

public class DependencyInjectionTests
{
    [Fact]
    public void Registers_a_singleton_client()
    {
        var services = new ServiceCollection();
        services.AddHawkSearch(o => { o.Engine = "demoengine"; o.ClientGuid = "abc"; });
        using var sp = services.BuildServiceProvider();
        var a = sp.GetRequiredService<HawkSearchClient>();
        Assert.Same(a, sp.GetRequiredService<HawkSearchClient>());
        Assert.Equal("demoengine", a.Options.Engine);
    }
}

public class SmartSearchTests
{
    [Fact]
    public async Task Sends_request_type_and_image_data()
    {
        var h = new FakeHandler(FakeHandler.Sample("search.json"));
        var image = SearchRequest.ToImageData(new byte[] { 1, 2, 3 }, "image/PNG");
        Assert.Equal("data:image/png;base64,AQID", image);
        await FakeHandler.Client(h).Search.SearchAsync(new SearchRequest { RequestType = RequestTypes.ImageSearch, ImageData = image });
        using var json = JsonDocument.Parse(h.Requests[0].Body);
        Assert.Equal("ImageSearch", json.RootElement.GetProperty("RequestType").GetString());
        Assert.Equal(image, json.RootElement.GetProperty("ImageData").GetString());
    }

    [Fact]
    public async Task Leaves_both_out_of_a_keyword_search()
    {
        var h = new FakeHandler(FakeHandler.Sample("search.json"));
        await FakeHandler.Client(h).Search.SearchAsync("drill");
        using var json = JsonDocument.Parse(h.Requests[0].Body);
        Assert.False(json.RootElement.TryGetProperty("RequestType", out _));
        Assert.False(json.RootElement.TryGetProperty("ImageData", out _));
    }

    [Fact]
    public async Task Image_without_image_search_type_is_refused()
    {
        var h = new FakeHandler(FakeHandler.Sample("search.json"));
        var client = FakeHandler.Client(h);
        await Assert.ThrowsAsync<ArgumentException>(() => client.Search.SearchAsync(new SearchRequest { ImageData = "data:image/jpeg;base64,AQID" }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.Search.SearchAsync(new SearchRequest { RequestType = RequestTypes.ConceptSearch, ImageData = "data:image/jpeg;base64,AQID" }));
        Assert.Empty(h.Requests);
        Assert.Throws<ArgumentException>(() => SearchRequest.ToImageData(new byte[] { 1 }, "text/plain"));
        Assert.Throws<ArgumentException>(() => SearchRequest.ToImageData(Array.Empty<byte>()));
    }
}
