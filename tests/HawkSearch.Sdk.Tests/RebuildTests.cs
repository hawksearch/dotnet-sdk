using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using HawkSearch.Sdk.Indexing;

namespace HawkSearch.Sdk.Tests;

/// <summary>A pretend engine for the rebuild: keeps its indexes and the current one, answers like HawkSearch.</summary>
public sealed class FakeEngine
{
    public List<string> Indexes { get; } = new();
    public string? Current { get; set; }
    public List<string> Calls { get; } = new();
    public Dictionary<string, int> Stored { get; } = new();
    public int RejectEvery { get; set; }            // reject every Nth item
    public string[] IgnoredFields { get; set; } = Array.Empty<string>();
    public Func<int, int?> SearchCount { get; set; } = _ => null; // attempt → count (null = stored count of current, -1 = 400)
    private int created, searches;

    public FakeHandler Handler() => new(Respond);

    private HttpResponseMessage Respond(HttpRequestMessage r)
    {
        var path = r.RequestUri!.AbsolutePath.TrimEnd('/');
        var body = r.Content == null ? null : JsonNode.Parse(r.Content.ReadAsStringAsync().Result);
        var index = body?["IndexName"]?.GetValue<string>();
        Calls.Add(path.Split('/').Last() + (index != null ? ":" + index : ""));
        switch (path)
        {
            case "/api/v2/indexing":
                return Indexes.Count == 0 ? Json("{\"Message\":\"There are no indices.\"}", HttpStatusCode.BadRequest) : Json(new { IndexNames = Indexes });
            case "/api/v2/indexing/current":
                return Current == null ? Json("{}", HttpStatusCode.BadRequest) : Json(new { IndexName = Current });
            case "/api/v2/indexing/create":
                var name = $"engine.new{++created}";
                if (Indexes.Count >= 2) return Json("{\"Message\":\"Maximum number of indexes reached.\"}", HttpStatusCode.BadRequest);
                Indexes.Add(name);
                Stored[name] = 0;
                return Json(new { IndexName = name });
            case "/api/v2/indexing/delete-index":
                Indexes.Remove(index!);
                return Json("{}");
            case "/api/v2/indexing/set-current":
                Current = index;
                return Json("{}");
            case "/api/v2/indexing/index-items":
                var items = body!["Items"]!.AsArray();
                int ok = 0, failed = 0;
                var statuses = new List<object>();
                for (var i = 0; i < items.Count; i++)
                {
                    var reject = RejectEvery > 0 && (Stored[index!] + ok + failed + 1) % RejectEvery == 0;
                    if (reject) failed++; else ok++;
                    statuses.Add(new { Status = reject ? "Failed" : "Succeeded", IgnoredFields = IgnoredFields.Length > 0 ? JsonSerializer.Serialize(IgnoredFields) : null });
                }
                Stored[index!] += ok;
                return Json(new { Summary = new { Succeeded = ok, Warnings = 0, Failed = failed }, Items = statuses });
            case "/api/v2/search":
                var n = SearchCount(++searches);
                if (n == -1) return Json("{\"Message\":\"There are no indices.\"}", HttpStatusCode.BadRequest);
                return Json(new { Success = true, Pagination = new { NofResults = n ?? Stored.GetValueOrDefault(Current ?? "", 0) }, Results = Array.Empty<object>() });
            default:
                return Json("{}"); // rebuild-all, hierarchy upsert/rebuild
        }
    }

    private static HttpResponseMessage Json(object o, HttpStatusCode s = HttpStatusCode.OK)
        => new(s) { Content = new StringContent(o as string ?? JsonSerializer.Serialize(o), Encoding.UTF8, "application/json") };
}

public class RebuildTests
{
    private static (HawkSearchClient Client, FakeEngine Engine) Setup(Action<FakeEngine>? arrange = null)
    {
        var engine = new FakeEngine();
        engine.Indexes.AddRange(new[] { "engine.live", "engine.leftover" });
        engine.Current = "engine.live";
        engine.Stored["engine.live"] = 5;
        arrange?.Invoke(engine);
        return (FakeHandler.Client(engine.Handler(), o => { o.ApiKey = "k"; o.IndexingBatchSize = 4; }), engine);
    }

    private static IEnumerable<IndexDocument> Docs(int n) => Enumerable.Range(1, n).Select(i => new IndexDocument().Set("id", i.ToString()).Set("name", $"Item {i}"));

    private static RebuildOptions Fast(Action<RebuildOptions>? change = null)
    {
        var o = new RebuildOptions { SearchCheckInterval = TimeSpan.FromMilliseconds(1), SearchCheckTimeout = TimeSpan.FromMilliseconds(200) };
        change?.Invoke(o);
        return o;
    }

    [Fact]
    public async Task Happy_path_switches_in_the_safe_order()
    {
        var (client, engine) = Setup();
        var steps = new List<RebuildStep>();
        var result = await client.Indexing.RebuildAsync(Docs(10),
            Fast(o => o.Hierarchies = new[] { new Hierarchy { HierarchyId = "1", Name = "Tools" } }),
            new SyncProgress<RebuildProgress>(p => steps.Add(p.Step)));

        Assert.Equal("engine.new1", result.IndexName);
        Assert.Equal("engine.live", result.PreviousIndex);
        Assert.True(result.Switched);
        Assert.Equal(10, result.Sent);
        Assert.Equal(10, result.Indexing.Stored);
        Assert.Equal(3, result.Indexing.Batches);
        Assert.Equal(10, result.SearchCount);
        Assert.Equal(new[] { "engine.leftover" }, result.DeletedIndexes);
        Assert.Equal("engine.new1", engine.Current);
        Assert.Contains("engine.live", engine.Indexes); // previous kept as the fallback
        Assert.DoesNotContain("engine.leftover", engine.Indexes);

        // hierarchy before items; rebuild before the switch; search after it
        var c = engine.Calls;
        Assert.True(c.IndexOf("upsert:engine.new1") < c.IndexOf("index-items:engine.new1"));
        Assert.True(c.IndexOf("rebuild:engine.new1") < c.IndexOf("index-items:engine.new1"));
        Assert.True(c.IndexOf("rebuild-all:engine.new1") < c.IndexOf("set-current:engine.new1"));
        Assert.True(c.IndexOf("set-current:engine.new1") < c.IndexOf("search"));
        Assert.Equal(RebuildStep.Done, steps.Last());
        Assert.Contains(RebuildStep.Items, steps);
    }

    [Fact]
    public async Task A_rejected_item_stops_before_the_switch_and_removes_the_new_index()
    {
        var (client, engine) = Setup(e => e.RejectEvery = 7);
        var e = await Assert.ThrowsAsync<RebuildException>(() => client.Indexing.RebuildAsync(Docs(10), Fast()));
        Assert.Equal(RebuildStep.Verifying, e.Step);
        Assert.Contains("rejected 1 of 10", e.Message);
        Assert.Contains("Search still uses engine.live", e.Message);
        Assert.Equal("engine.live", engine.Current);
        Assert.DoesNotContain("engine.new1", engine.Indexes);
        Assert.DoesNotContain(engine.Calls, x => x.StartsWith("set-current"));
    }

    [Fact]
    public async Task Too_few_items_never_replace_a_good_index()
    {
        var (client, engine) = Setup();
        var e = await Assert.ThrowsAsync<RebuildException>(() => client.Indexing.RebuildAsync(Docs(3), Fast(o => o.MinimumItems = 1000)));
        Assert.Contains("at least 1000", e.Message);
        Assert.Equal("engine.live", engine.Current);
    }

    [Fact]
    public async Task An_empty_source_fails_by_default()
    {
        var (client, engine) = Setup();
        await Assert.ThrowsAsync<RebuildException>(() => client.Indexing.RebuildAsync(Docs(0), Fast()));
        Assert.Equal("engine.live", engine.Current);
    }

    [Fact]
    public async Task Ignored_fields_are_reported_or_fail_when_asked()
    {
        var (client, _) = Setup(e => e.IgnoredFields = new[] { "colour" });
        var ok = await client.Indexing.RebuildAsync(Docs(2), Fast());
        Assert.Contains("colour", ok.Indexing.IgnoredFields);

        var (strict, engine) = Setup(e => e.IgnoredFields = new[] { "colour" });
        var e = await Assert.ThrowsAsync<RebuildException>(() => strict.Indexing.RebuildAsync(Docs(2), Fast(o => o.FailOnIgnoredFields = true)));
        Assert.Contains("colour", e.Message);
        Assert.Equal("engine.live", engine.Current);
    }

    [Fact]
    public async Task Search_that_finds_nothing_switches_back()
    {
        var (client, engine) = Setup(e => e.SearchCount = _ => 0);
        var e = await Assert.ThrowsAsync<RebuildException>(() => client.Indexing.RebuildAsync(Docs(4), Fast()));
        Assert.Equal(RebuildStep.CheckingSearch, e.Step);
        Assert.Contains("switched back to engine.live", e.Message);
        Assert.Equal("engine.live", engine.Current);
        Assert.False(e.Result.Switched);
    }

    [Fact]
    public async Task Search_waits_for_a_new_engine_to_answer()
    {
        var (client, engine) = Setup(e => e.SearchCount = attempt => attempt < 3 ? -1 : null);
        var result = await client.Indexing.RebuildAsync(Docs(4), Fast(o => o.SearchCheckTimeout = TimeSpan.FromSeconds(5)));
        Assert.Equal(4, result.SearchCount);
        Assert.Equal(3, engine.Calls.Count(c => c == "search"));
    }

    [Fact]
    public async Task Exact_count_is_only_required_when_asked()
    {
        var (client, _) = Setup(e => e.SearchCount = _ => 3); // e.g. visibility rules hide one item
        var ok = await client.Indexing.RebuildAsync(Docs(4), Fast());
        Assert.Equal(3, ok.SearchCount);

        var (strict, engine) = Setup(e => e.SearchCount = _ => 3);
        var e = await Assert.ThrowsAsync<RebuildException>(() => strict.Indexing.RebuildAsync(Docs(4), Fast(o => o.RequireExactSearchCount = true)));
        Assert.Contains("finds 3 items, 4 were stored", e.Message);
        Assert.Equal("engine.live", engine.Current);
    }

    [Fact]
    public async Task Test_run_leaves_the_new_index_non_current()
    {
        var (client, engine) = Setup();
        var result = await client.Indexing.RebuildAsync(Docs(4), Fast(o => o.SetCurrent = false));
        Assert.False(result.Switched);
        Assert.Equal("engine.live", engine.Current);
        Assert.Contains("engine.new1", engine.Indexes);
        Assert.DoesNotContain(engine.Calls, c => c.StartsWith("set-current") || c == "search");
    }

    [Fact]
    public async Task First_rebuild_on_a_new_engine()
    {
        var engine = new FakeEngine();
        var client = FakeHandler.Client(engine.Handler(), o => o.ApiKey = "k");
        var result = await client.Indexing.RebuildAsync(Docs(2), Fast());
        Assert.Null(result.PreviousIndex);
        Assert.Equal("engine.new1", engine.Current);
    }

    [Fact]
    public async Task Cancelling_before_the_switch_keeps_the_live_index()
    {
        var (client, engine) = Setup();
        using var cts = new CancellationTokenSource();
        IEnumerable<IndexDocument> Source()
        {
            foreach (var d in Docs(10))
            {
                if (d["id"] is List<string> id && id[0] == "6") cts.Cancel();
                yield return d;
            }
        }
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.Indexing.RebuildAsync(Source(), Fast(), cancellationToken: cts.Token));
        Assert.Equal("engine.live", engine.Current);
        Assert.DoesNotContain("engine.new1", engine.Indexes);
    }

    [Fact]
    public async Task Needs_the_api_key()
    {
        var client = FakeHandler.Client(new FakeEngine().Handler());
        var e = await Assert.ThrowsAsync<RebuildException>(() => client.Indexing.RebuildAsync(Docs(1)));
        Assert.IsType<InvalidOperationException>(e.InnerException);
    }
}

/// <summary>Reports immediately (Progress&lt;T&gt; posts to the thread pool).</summary>
public sealed class SyncProgress<T>(Action<T> report) : IProgress<T>
{
    public void Report(T value) => report(value);
}
