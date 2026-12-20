using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HawkSearch.Sdk.Search
{
    /// <summary>
    /// HawkSearch's answer to a search. Every property HawkSearch sends that isn't modelled here is kept in
    /// <see cref="Extra"/>, so nothing is lost when the API adds fields.
    /// </summary>
    public class SearchResponse
    {
        /// <summary>False when HawkSearch could not run the search.</summary>
        public bool Success { get; set; }

        /// <summary>Id of this search. Send it with the search and click tracking events.</summary>
        public Guid? TrackingId { get; set; }

        /// <summary>The keyword searched.</summary>
        public string? Keyword { get; set; }

        /// <summary>The corrected keyword HawkSearch searched instead, when the typed one had no results ("drll" → "drill").</summary>
        public string? AdjustedKeyword { get; set; }

        /// <summary>Spelling suggestions ("Did you mean").</summary>
        public List<string> DidYouMean { get; set; } = new List<string>();

        /// <summary>The results on this page.</summary>
        public List<SearchResult> Results { get; set; } = new List<SearchResult>();

        /// <summary>Totals and page sizes.</summary>
        public Pagination Pagination { get; set; } = new Pagination();

        /// <summary>The facets, in display order.</summary>
        public List<Facet> Facets { get; set; } = new List<Facet>();

        /// <summary>The facet values currently selected, by facet field.</summary>
        public Dictionary<string, Selection> Selections { get; set; } = new Dictionary<string, Selection>();

        /// <summary>Sort options.</summary>
        public Sorting Sorting { get; set; } = new Sorting();

        /// <summary>A keyword redirect: when <see cref="Redirect.Location"/> is set, send the visitor there.</summary>
        public Redirect Redirect { get; set; } = new Redirect();

        /// <summary>Banners (merchandising) for this search, by zone.</summary>
        public Merchandising Merchandising { get; set; } = new Merchandising();

        /// <summary>Featured items for this search, by zone.</summary>
        public FeaturedItems FeaturedItems { get; set; } = new FeaturedItems();

        /// <summary>Landing pages: the page heading set in the Workbench.</summary>
        public string? PageHeading { get; set; }
        /// <summary>Landing pages: the page name.</summary>
        public string? Name { get; set; }
        /// <summary>Landing pages: the HTML title.</summary>
        public string? HeaderTitle { get; set; }
        /// <summary>Landing pages: meta description.</summary>
        public string? MetaDescription { get; set; }
        /// <summary>Landing pages: meta keywords.</summary>
        public string? MetaKeywords { get; set; }
        /// <summary>Landing pages: meta robots.</summary>
        public string? MetaRobots { get; set; }
        /// <summary>Landing pages: canonical URL.</summary>
        public string? RelCanonical { get; set; }
        /// <summary>Landing pages: custom HTML set in the Workbench.</summary>
        public string? CustomHtml { get; set; }

        /// <summary>How long the search took inside HawkSearch, in milliseconds.</summary>
        public long SearchDuration { get; set; }

        /// <summary>Everything else HawkSearch sent.</summary>
        [JsonExtensionData]
        public Dictionary<string, JsonElement>? Extra { get; set; }
    }

    /// <summary>One result.</summary>
    public class SearchResult
    {
        /// <summary>The document id (your primary key).</summary>
        public string DocId { get; set; } = "";
        /// <summary>Relevance score.</summary>
        public double Score { get; set; }
        /// <summary>The document's fields. Use <see cref="HawkDocument.GetValue"/> for the first value of a field.</summary>
        public HawkDocument Document { get; set; } = new HawkDocument();
        /// <summary>Highlighted fragments, by field.</summary>
        public Dictionary<string, JsonElement>? BestFragments { get; set; }
        /// <summary>True when a pin rule placed this result.</summary>
        public bool IsPin { get; set; }
        /// <summary>Everything else HawkSearch sent.</summary>
        [JsonExtensionData]
        public Dictionary<string, JsonElement>? Extra { get; set; }
    }

    /// <summary>
    /// A document's fields as HawkSearch returns them: mostly arrays of strings ("name": ["Drill"]), sometimes objects
    /// (variants). Read values with <see cref="GetValue"/> and <see cref="GetValues"/>.
    /// </summary>
    public class HawkDocument : Dictionary<string, JsonElement>
    {
        /// <summary>Creates an empty document (field names are case-insensitive).</summary>
        public HawkDocument() : base(StringComparer.OrdinalIgnoreCase) { }

        /// <summary>The first value of a field as text, or null when the field is missing or empty.</summary>
        public string? GetValue(string field)
        {
            var values = GetValues(field);
            return values.Count > 0 ? values[0] : null;
        }

        /// <summary>Every value of a field as text (an empty list when the field is missing).</summary>
        public IReadOnlyList<string> GetValues(string field)
        {
            if (!TryGetValue(field, out var el)) return Array.Empty<string>();
            var list = new List<string>();
            if (el.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in el.EnumerateArray()) { var s = AsText(item); if (s != null) list.Add(s); }
            }
            else
            {
                var s = AsText(el);
                if (s != null) list.Add(s);
            }
            return list;
        }

        private static string? AsText(JsonElement el) => el.ValueKind switch
        {
            JsonValueKind.String => el.GetString(),
            JsonValueKind.Null or JsonValueKind.Undefined => null,
            _ => el.GetRawText(),
        };
    }

    /// <summary>Result totals and page-size options.</summary>
    public class Pagination
    {
        /// <summary>Total results.</summary>
        public int NofResults { get; set; }
        /// <summary>Current page (from 1).</summary>
        public int CurrentPage { get; set; }
        /// <summary>Results per page.</summary>
        public int MaxPerPage { get; set; }
        /// <summary>Number of pages.</summary>
        public int NofPages { get; set; }
        /// <summary>Page-size options.</summary>
        public List<PageSizeOption> Items { get; set; } = new List<PageSizeOption>();
    }

    /// <summary>A page-size option.</summary>
    public class PageSizeOption
    {
        /// <summary>Label, e.g. "24 Items Per Page".</summary>
        public string? Label { get; set; }
        /// <summary>Page size.</summary>
        public int PageSize { get; set; }
        /// <summary>The size in use.</summary>
        public bool Selected { get; set; }
        /// <summary>The engine's default.</summary>
        public bool Default { get; set; }
    }

    /// <summary>A facet (filter).</summary>
    public class Facet
    {
        /// <summary>Facet id.</summary>
        public int FacetId { get; set; }
        /// <summary>Display name.</summary>
        public string Name { get; set; } = "";
        /// <summary>The field it filters on. Use it as the key in <see cref="SearchRequest.FacetSelections"/> (or ParamName when set).</summary>
        public string Field { get; set; } = "";
        /// <summary>Name to use in FacetSelections and addresses, when different from Field.</summary>
        public string? ParamName { get; set; }
        /// <summary>checkbox, link, slider, swatch, nestedcheckbox, nestedlinklist, rangeslider, …</summary>
        public string? FacetType { get; set; }
        /// <summary>string, numeric, range, tab, …</summary>
        public string? FieldType { get; set; }
        /// <summary>Data type.</summary>
        public string? DataType { get; set; }
        /// <summary>truncating, scrolling, …</summary>
        public string? DisplayType { get; set; }
        /// <summary>Numeric values.</summary>
        public bool IsNumeric { get; set; }
        /// <summary>Values are prices.</summary>
        public bool IsCurrency { get; set; }
        /// <summary>Currency symbol for price facets.</summary>
        public string? CurrencySymbol { get; set; }
        /// <summary>Shown (hidden facets can still filter).</summary>
        public bool IsVisible { get; set; } = true;
        /// <summary>Can be collapsed.</summary>
        public bool IsCollapsible { get; set; }
        /// <summary>Starts collapsed.</summary>
        public bool IsCollapsedDefault { get; set; }
        /// <summary>Show a "more" link after this many values.</summary>
        public int TruncateThreshold { get; set; }
        /// <summary>Tooltip.</summary>
        public string? Tooltip { get; set; }
        /// <summary>Show counts next to values.</summary>
        public bool ShowItemsCount { get; set; }
        /// <summary>The values.</summary>
        public List<FacetValue> Values { get; set; } = new List<FacetValue>();
        /// <summary>Range facets: the ranges.</summary>
        public List<JsonElement>? Ranges { get; set; }
        /// <summary>Swatch facets: colour or image per value.</summary>
        public List<JsonElement>? SwatchData { get; set; }
        /// <summary>Everything else HawkSearch sent.</summary>
        [JsonExtensionData]
        public Dictionary<string, JsonElement>? Extra { get; set; }

        /// <summary>The key to use in <see cref="SearchRequest.FacetSelections"/>.</summary>
        public string SelectionKey => string.IsNullOrEmpty(ParamName) ? Field : ParamName!;
    }

    /// <summary>A facet value.</summary>
    public class FacetValue
    {
        /// <summary>Label to show.</summary>
        public string? Label { get; set; }
        /// <summary>Value to send in FacetSelections.</summary>
        public string? Value { get; set; }
        /// <summary>Matching results.</summary>
        public int Count { get; set; }
        /// <summary>Currently selected.</summary>
        public bool Selected { get; set; }
        /// <summary>Child values (nested facets).</summary>
        public List<FacetValue> Children { get; set; } = new List<FacetValue>();
        /// <summary>Everything else HawkSearch sent.</summary>
        [JsonExtensionData]
        public Dictionary<string, JsonElement>? Extra { get; set; }
    }

    /// <summary>The values selected in one facet.</summary>
    public class Selection
    {
        /// <summary>Facet label.</summary>
        public string? Label { get; set; }
        /// <summary>Selected values.</summary>
        public List<SelectionItem> Items { get; set; } = new List<SelectionItem>();
    }

    /// <summary>A selected value.</summary>
    public class SelectionItem
    {
        /// <summary>Label to show.</summary>
        public string? Label { get; set; }
        /// <summary>Value as sent.</summary>
        public string? Value { get; set; }
    }

    /// <summary>Sort options.</summary>
    public class Sorting
    {
        /// <summary>The options.</summary>
        public List<SortOption> Items { get; set; } = new List<SortOption>();
    }

    /// <summary>A sort option.</summary>
    public class SortOption
    {
        /// <summary>Label to show.</summary>
        public string? Label { get; set; }
        /// <summary>Value to send as <see cref="SearchRequest.SortBy"/>.</summary>
        public string? Value { get; set; }
        /// <summary>The engine's default.</summary>
        public bool IsDefault { get; set; }
        /// <summary>In use.</summary>
        public bool Selected { get; set; }
    }

    /// <summary>A keyword redirect.</summary>
    public class Redirect
    {
        /// <summary>Where to send the visitor (null when there is no redirect).</summary>
        public string? Location { get; set; }
        /// <summary>Link target.</summary>
        public string? Target { get; set; }
    }

    /// <summary>Banners.</summary>
    public class Merchandising
    {
        /// <summary>The banners.</summary>
        public List<Banner> Items { get; set; } = new List<Banner>();
    }

    /// <summary>A banner placed by a campaign.</summary>
    public class Banner
    {
        /// <summary>Banner id (for banner tracking events).</summary>
        public int BannerId { get; set; }
        /// <summary>Campaign id (for banner tracking events).</summary>
        public int CampaignId { get; set; }
        /// <summary>Zone the banner belongs in, e.g. "Top".</summary>
        public string? Zone { get; set; }
        /// <summary>Title.</summary>
        public string? Title { get; set; }
        /// <summary>Banner HTML (custom banners). Trusted content from your Workbench.</summary>
        public string? Html { get; set; }
        /// <summary>Image banners: image address.</summary>
        public string? ImageUrl { get; set; }
        /// <summary>Image banners: link.</summary>
        public string? ForwardUrl { get; set; }
        /// <summary>Image banners: alt text.</summary>
        public string? AltTag { get; set; }
        /// <summary>Content type, e.g. "image" or "custom".</summary>
        public string? ContentType { get; set; }
        /// <summary>Everything else HawkSearch sent.</summary>
        [JsonExtensionData]
        public Dictionary<string, JsonElement>? Extra { get; set; }
    }

    /// <summary>Featured items.</summary>
    public class FeaturedItems
    {
        /// <summary>The featured item zones, as HawkSearch sends them.</summary>
        public List<JsonElement> Items { get; set; } = new List<JsonElement>();
    }
}
