using System.Net;
using System.Text;
using System.Text.Json;
using HawkSearch.Sdk.Search;
using HawkSearch.Sdk.SmartResponse;

namespace HawkSearch.Sdk.Tests;

public class SmartResponseTests
{
    private static HawkSearchClient Client(FakeHandler handler) => FakeHandler.Client(handler, o => o.SmartResponse = new SmartResponseOptions
    {
        AccountId = "e3662",
        AgentId = "00216b57512d4c1390f7fe51ec226241",
    });

    private static FakeHandler Stream(string text) => new(_ => new HttpResponseMessage(HttpStatusCode.OK)
    {
        Content = new StringContent(text, Encoding.UTF8, "text/event-stream"),
    });

    [Fact]
    public async Task Ask_sends_the_assistant_request_and_reads_the_answer()
    {
        var handler = new FakeHandler(FakeHandler.Sample("smart-response.json"));
        var answer = await Client(handler).SmartResponse.AskAsync(" breaker for a panel ");

        var (request, body) = Assert.Single(handler.Requests);
        Assert.Equal("https://assistant-prod.hawksearch.net/invocations", request.RequestUri!.ToString());
        using var json = JsonDocument.Parse(body);
        Assert.Equal("e3662", json.RootElement.GetProperty("accountId").GetString());
        Assert.Equal("00216b57512d4c1390f7fe51ec226241", json.RootElement.GetProperty("agentId").GetString());
        Assert.Equal("smartResponse", json.RootElement.GetProperty("action").GetString());
        Assert.False(json.RootElement.GetProperty("stream").GetBoolean());
        Assert.Equal("breaker for a panel", json.RootElement.GetProperty("query").GetString());
        Assert.False(json.RootElement.TryGetProperty("searchEndpoint", out _));

        Assert.StartsWith("Given your search for a breaker", answer.Recommendation);
        var item = Assert.Single(answer.Results);
        Assert.Equal("121859", item.DocId);
        Assert.StartsWith("Eaton HFD3080", item.GetField("name"));
        Assert.Equal("9.94", item.GetField("price"));
        Assert.Null(item.GetField("length")); // [""] counts as empty
        Assert.Null(item.GetField("no_such_field"));
    }

    [Fact]
    public async Task Stream_gives_text_then_results_then_done()
    {
        var handler = Stream(FakeHandler.Sample("smart-response-stream.txt"));
        var updates = new List<SmartResponseUpdate>();
        await foreach (var u in Client(handler).SmartResponse.StreamAsync("breaker for a panel")) updates.Add(u);

        Assert.True(JsonDocument.Parse(handler.Requests[0].Body).RootElement.GetProperty("stream").GetBoolean());
        Assert.Equal("text/event-stream", FakeHandler.Header(handler.Requests[0].Request, "Accept"));
        var texts = updates.TakeWhile(u => u.Kind == SmartResponseUpdateKind.Text).ToList();
        Assert.True(texts.Count > 100);
        Assert.Equal("Based", texts[0].Delta);
        Assert.Equal(string.Concat(texts.Select(t => t.Delta)), texts[^1].Answer);
        Assert.StartsWith("Based on your search for a breaker for a panel, I recommend the Eaton HFD3080", texts[^1].Answer);
        var results = updates[texts.Count];
        Assert.Equal(SmartResponseUpdateKind.Results, results.Kind);
        Assert.Equal("121859", Assert.Single(results.Results).DocId);
        Assert.Equal(SmartResponseUpdateKind.Done, updates[^1].Kind);
        Assert.Equal(texts[^1].Answer, updates[^1].Answer);
        Assert.Equal(texts.Count + 2, updates.Count); // "session" is skipped
    }

    [Fact]
    public async Task Stream_handles_crlf_and_split_data_lines()
    {
        var text = "event: session\r\ndata: {\"sessionId\": \"x\"}\r\n\r\nevent: text\r\ndata: {\"delta\": \"Hello\"}\r\n\r\nevent: text\r\ndata: {\"delta\": \" there\"}\r\n\r\nevent: done\r\ndata: {}\r\n\r\n";
        var updates = new List<SmartResponseUpdate>();
        await foreach (var u in Client(Stream(text)).SmartResponse.StreamAsync("hi")) updates.Add(u);
        Assert.Equal("Hello there", updates[^1].Answer);
        Assert.Equal(SmartResponseUpdateKind.Done, updates[^1].Kind);
    }

    [Fact]
    public async Task SearchEndpoint_and_ApiUrl_are_sent_when_set()
    {
        var handler = new FakeHandler("{\"recommendation\":\"\"}");
        var hs = FakeHandler.Client(handler, o => o.SmartResponse = new SmartResponseOptions
        {
            AccountId = "11824",
            AgentId = "abc",
            ApiUrl = new Uri("https://assistant.example.com/"),
            SearchEndpoint = new Uri("https://searchapi-test.hawksearch.net/"),
        });
        var answer = await hs.SmartResponse.AskAsync("robots");
        Assert.Equal("https://assistant.example.com/invocations", handler.Requests[0].Request.RequestUri!.ToString());
        Assert.Equal("https://searchapi-test.hawksearch.net", JsonDocument.Parse(handler.Requests[0].Body).RootElement.GetProperty("searchEndpoint").GetString());
        Assert.Equal("", answer.Recommendation);
        Assert.Empty(answer.Results);
    }

    [Fact]
    public async Task Unknown_agent_throws_with_the_service_message()
    {
        var handler = new FakeHandler("{\"error\":\"agent not found\"}", HttpStatusCode.NotFound);
        var e = await Assert.ThrowsAsync<HawkSearchException>(() => Client(handler).SmartResponse.AskAsync("drill"));
        Assert.Equal(HttpStatusCode.NotFound, e.StatusCode);
        Assert.Contains("agent not found", e.ResponseBody);
        var s = await Assert.ThrowsAsync<HawkSearchException>(async () => { await foreach (var _ in Client(handler).SmartResponse.StreamAsync("drill")) { } });
        Assert.Contains("agent not found", s.ResponseBody);
    }

    [Fact]
    public async Task Missing_settings_or_query_are_refused_before_any_call()
    {
        var handler = new FakeHandler();
        await Assert.ThrowsAsync<InvalidOperationException>(() => FakeHandler.Client(handler).SmartResponse.AskAsync("drill"));
        await Assert.ThrowsAsync<ArgumentException>(() => Client(handler).SmartResponse.AskAsync("  "));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public void Settings_bind_from_configuration_shape()
    {
        var options = JsonSerializer.Deserialize<HawkSearchOptions>("{\"Engine\":\"b2bdemosite\",\"ClientGuid\":\"x\",\"SmartResponse\":{\"AccountId\":\"e3662\",\"AgentId\":\"a1\"}}")!;
        Assert.Equal("e3662", options.SmartResponse!.AccountId);
        Assert.Equal("https://assistant-prod.hawksearch.net/", options.SmartResponse.ApiUrl.ToString());
    }

    [Fact]
    public async Task The_search_request_is_sent_as_an_object_without_page_and_sort()
    {
        var handler = new FakeHandler(FakeHandler.Sample("smart-response.json"));
        var search = new SearchRequest
        {
            Keyword = "breaker",
            PageNo = 3,
            MaxPerPage = 48,
            SortBy = "price",
            FacetSelections = new() { ["manufacturer_name"] = new() { "Murray" } },
        };
        await Client(handler).SmartResponse.AskAsync("breaker", search);
        var sent = JsonDocument.Parse(handler.Requests[0].Body).RootElement.GetProperty("searchRequestJson");
        Assert.Equal(JsonValueKind.Object, sent.ValueKind);
        Assert.Equal("breaker", sent.GetProperty("Keyword").GetString());
        Assert.Equal("Murray", sent.GetProperty("FacetSelections").GetProperty("manufacturer_name")[0].GetString());
        Assert.Equal("00000000000000000000000000000abc", sent.GetProperty("ClientGuid").GetString());
        Assert.False(sent.TryGetProperty("PageNo", out _));
        Assert.False(sent.TryGetProperty("SortBy", out _));
        Assert.False(sent.TryGetProperty("MaxPerPage", out _));
        Assert.Equal(3, search.PageNo); // the caller's request is left as it was

        // Without one, nothing extra is sent
        await Client(handler).SmartResponse.AskAsync("breaker");
        Assert.False(JsonDocument.Parse(handler.Requests[1].Body).RootElement.TryGetProperty("searchRequestJson", out _));

        // Streaming sends it too, and fills in the keyword when the request has none
        var stream = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("event: done\ndata: {}\n\n", Encoding.UTF8, "text/event-stream") });
        await foreach (var _ in Client(stream).SmartResponse.StreamAsync("drill", new SearchRequest { FacetSelections = new() { ["brand"] = new() { "Milwaukee" } } })) { }
        Assert.Equal("drill", JsonDocument.Parse(stream.Requests[0].Body).RootElement.GetProperty("searchRequestJson").GetProperty("Keyword").GetString());
    }
}
