using HawkSearch.Sdk.SmartResponse;
using HawkSearch.Sdk.Search;

namespace HawkSearch.Sdk.Tests;

/// <summary>
/// Read-only calls to HawkSearch's public B2B Demo engine (search, autocomplete, recommendations). Skipped unless
/// HAWKSEARCH_LIVE=1. No tracking events and nothing that needs an API key.
/// </summary>
public class LiveTests
{
    private static readonly bool Enabled = Environment.GetEnvironmentVariable("HAWKSEARCH_LIVE") == "1";

    private static HawkSearchClient Client() => new(new HawkSearchOptions
    {
        Engine = "b2bdemosite",
        ClientGuid = "245df0f1809f40058410e18cd04287c6",
        ApplicationName = "HawkSearch.Sdk.Tests",
    });

    private static readonly HawkSearchVisitor Visitor = HawkSearchVisitor.CreateNew("203.0.113.10", "HawkSearch.Sdk.Tests (live, read-only)");

    [SkippableFactAttribute]
    public async Task Search_facets_paging_and_sorting()
    {
        if (!Enabled) return;
        var hs = Client();
        var all = await hs.Search.SearchAsync(new SearchRequest { Keyword = "lighting", MaxPerPage = 48, PageNo = 1 }, Visitor);
        Assert.True(all.Success);
        Assert.Equal(48, all.Results.Count); // a size from the engine's pagination set (24/48/96)
        Assert.True(all.Pagination.NofResults > 48);
        var maker = all.Facets.First(f => f.Field == "manufacturer_name").Values.First();
        var filtered = await hs.Search.SearchAsync(new SearchRequest
        {
            Keyword = "lighting",
            MaxPerPage = 48,
            FacetSelections = new() { ["manufacturer_name"] = new() { maker.Value! } },
        }, Visitor);
        Assert.Equal(maker.Count, filtered.Pagination.NofResults);
        Assert.All(filtered.Results, r => Assert.Equal(maker.Value, r.Document.GetValue("manufacturer_name")));
        var page2 = await hs.Search.SearchAsync(new SearchRequest { Keyword = "lighting", MaxPerPage = 48, PageNo = 2 }, Visitor);
        Assert.Equal(2, page2.Pagination.CurrentPage);
        Assert.DoesNotContain(page2.Results, r => all.Results.Any(a => a.DocId == r.DocId));
    }

    [SkippableFactAttribute]
    public async Task Smart_search_concept_and_image_description()
    {
        if (!Enabled) return;
        var hs = Client();
        const string question = "something to light a parking lot at night";
        var keyword = await hs.Search.SearchAsync(new SearchRequest { Keyword = question }, Visitor);
        var concept = await hs.Search.SearchAsync(new SearchRequest { Keyword = question, RequestType = RequestTypes.ConceptSearch }, Visitor);
        Assert.True(concept.Results.Count > keyword.Results.Count); // the keywords alone find almost nothing
        var described = await hs.Search.SearchAsync(new SearchRequest { Keyword = "cordless drill", RequestType = RequestTypes.ImageSearch }, Visitor);
        Assert.NotEmpty(described.Results);
    }

    [SkippableFactAttribute]
    public async Task Landing_page_spelling_and_autocomplete()
    {
        if (!Enabled) return;
        var hs = Client();
        var landing = await hs.Search.SearchAsync(new SearchRequest { CustomUrl = "/lighting/" }, Visitor);
        Assert.Equal("Lighting", landing.PageHeading);
        var spell = await hs.Search.SearchAsync("drll", Visitor);
        Assert.Equal("drill", spell.AdjustedKeyword);
        var ac = await hs.Search.AutocompleteAsync("dri", Visitor);
        Assert.NotEmpty(ac.Products);
        Assert.False(string.IsNullOrEmpty(ac.Products[0].Link));
        Assert.False(string.IsNullOrEmpty(ac.Products[0].Thumb?.Url));
    }

    [SkippableFactAttribute]
    public async Task Instant_engage()
    {
        if (!Enabled) return;
        var ie = await Client().Search.InstantEngageAsync(Visitor); // Instant Engage is on for b2bdemosite (2026-12-22)
        Assert.True(ie.IsInstantEngage);
        Assert.NotEmpty(ie.Popular);
        Assert.All(ie.Products, p => Assert.False(string.IsNullOrEmpty(p.GetItemId())));
    }

    [SkippableFactAttribute]
    public async Task Recommendation_widget()
    {
        if (!Enabled) return;
        var widget = await Client().Recommendations.GetWidgetAsync(Guid.Parse("425ffd7a-dca4-4f80-a2bd-5faa8410c75f"), visitor: Visitor);
        Assert.NotNull(widget);
        Assert.NotEmpty(widget!.Items);
    }

    [SkippableFactAttribute]
    public async Task Smart_response_answers_and_streams()
    {
        if (!Enabled) return;
        var options = new HawkSearchOptions
        {
            Engine = "b2bdemosite",
            ClientGuid = "245df0f1809f40058410e18cd04287c6",
            ApplicationName = "HawkSearch.Sdk.Tests",
            SmartResponse = new() { AccountId = "e3662", AgentId = "00216b57512d4c1390f7fe51ec226241" },
        };
        var hs = new HawkSearchClient(options);
        var answer = await hs.SmartResponse.AskAsync("breaker for a 200 amp panel");
        // The wording and the number of items picked vary from answer to answer: check the shape only
        Assert.False(string.IsNullOrWhiteSpace(answer.Recommendation));
        Assert.All(answer.Results, r => Assert.False(string.IsNullOrEmpty(r.GetField("name"))));

        var texts = 0;
        SmartResponseUpdate? last = null;
        await foreach (var u in hs.SmartResponse.StreamAsync("breaker for a 200 amp panel"))
        {
            if (u.Kind == SmartResponseUpdateKind.Text) texts++;
            last = u;
        }
        Assert.True(texts > 10);

        // With the visitor's facets, the answer only uses items that match them
        var murray = await hs.SmartResponse.AskAsync("breaker", new SearchRequest { Keyword = "breaker", FacetSelections = new() { ["manufacturer_name"] = new() { "Murray" } } });
        Assert.All(murray.Results, r => Assert.Equal("Murray", r.GetField("manufacturer_name")));
        Assert.Equal(SmartResponseUpdateKind.Done, last!.Kind);
        Assert.False(string.IsNullOrWhiteSpace(last.Answer));
    }
}

/// <summary>A plain fact (named so it's clear these depend on HAWKSEARCH_LIVE).</summary>
public sealed class SkippableFactAttribute : FactAttribute { }
