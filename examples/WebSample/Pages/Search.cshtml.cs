using System.Net;
using HawkSearch.Sdk;
using HawkSearch.Sdk.Search;
using HawkSearch.Sdk.Tracking;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace WebSample.Pages;

/// <summary>
/// The search page: /search?q=…, and landing pages at /search/{custom url}/ (e.g. /search/lighting/).
/// Address parameters: q (keyword), f.{facet}=value (repeatable), sort, size, pg (page number; "page" is reserved by Razor Pages), r=1 (a refinement of the same search),
/// requestType (Smart Search: ConceptSearch, UnifiedSearch or ImageSearch, the parameter Rapid UI uses) and img (an uploaded picture's id, see ImageStore).
/// </summary>
public class SearchModel(HawkSearchClient hs, VisitorContext vc, ImageStore images, ILogger<SearchModel> log) : PageModel
{
    [BindProperty(SupportsGet = true)] public string? Slug { get; set; }
    [BindProperty(SupportsGet = true, Name = "q")] public string? Keyword { get; set; }
    [BindProperty(SupportsGet = true, Name = "sort")] public string? Sort { get; set; }
    [BindProperty(SupportsGet = true, Name = "size")] public int? Size { get; set; }
    [BindProperty(SupportsGet = true, Name = "pg")] public int? PageNo { get; set; }
    [BindProperty(SupportsGet = true, Name = "r")] public int? Refinement { get; set; }
    [BindProperty(SupportsGet = true, Name = "requestType")] public string? RequestType { get; set; }
    [BindProperty(SupportsGet = true, Name = "img")] public string? ImageId { get; set; }

    /// <summary>The search types the page switches between (image search has its own form in the header).</summary>
    public static readonly (string? Type, string Label)[] SearchTypes = [(null, "Keyword"), (RequestTypes.ConceptSearch, "Concept"), (RequestTypes.UnifiedSearch, "Unified")];
    public bool IsImageSearch => RequestType == RequestTypes.ImageSearch;
    /// <summary>An image search by an uploaded picture (not by a description).</summary>
    public bool HasImage { get; private set; }
    /// <summary>The address had a picture id, but the picture has expired (or the server restarted).</summary>
    public bool ImageExpired { get; private set; }

    public SearchResponse? Result { get; private set; }
    public Dictionary<string, List<string>> Selected { get; } = new(StringComparer.OrdinalIgnoreCase);
    public string? Error { get; private set; }
    public bool IsLanding => !string.IsNullOrWhiteSpace(Slug);
    /// <summary>Smart Response is set up (appsettings.json › HawkSearch › SmartResponse) and this is a keyword search.</summary>
    public bool ShowSmartResponse => hs.Options.SmartResponse != null && !IsLanding && !IsImageSearch && (Keyword?.Trim().Length ?? 0) >= 3;
    public string Heading => IsLanding ? (Result?.PageHeading ?? Result?.Name ?? Slug!.Trim('/'))
        : HasImage ? "Items like your picture"
        : string.IsNullOrWhiteSpace(Keyword) ? "All items"
        : IsImageSearch ? $"Items that look like “{Keyword}”"
        : $"Results for “{Keyword}”";

    /// <summary>The facet values in the address: ?f.manufacturer_name=Eaton&amp;f.amperage=100 A. Also used by /api/smart-response.</summary>
    public static Dictionary<string, List<string>> FacetsFrom(IQueryCollection query)
    {
        var facets = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, values) in query)
            if (key.StartsWith("f.", StringComparison.Ordinal) && key.Length > 2)
                facets[key[2..]] = values.Where(v => !string.IsNullOrEmpty(v)).Select(v => v!).ToList();
        return facets;
    }

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        foreach (var (field, values) in FacetsFrom(Request.Query)) Selected[field] = values;

        // Smart Search: only the known types; DefaultSearch is the same as none. Landing pages are plain searches.
        RequestType = IsLanding ? null : new[] { RequestTypes.ConceptSearch, RequestTypes.UnifiedSearch, RequestTypes.ImageSearch }
            .FirstOrDefault(t => string.Equals(t, RequestType, StringComparison.OrdinalIgnoreCase));
        string? imageData = null;
        if (IsImageSearch && !string.IsNullOrEmpty(ImageId))
        {
            imageData = images.Get(ImageId);
            HasImage = imageData != null;
            ImageExpired = !HasImage;
            if (HasImage) Keyword = null; // the picture is the search
            else ImageId = null;
        }
        // An image search needs a picture or a description: without either, show everything
        if (IsImageSearch && !HasImage && string.IsNullOrWhiteSpace(Keyword)) RequestType = null;

        var request = new SearchRequest
        {
            Keyword = IsLanding ? null : Keyword ?? "",
            RequestType = RequestType,
            ImageData = imageData,
            CustomUrl = IsLanding ? "/" + Slug!.Trim('/') + "/" : null,
            PageNo = PageNo is > 0 ? PageNo : null,
            MaxPerPage = Size is > 0 ? Size : null,
            SortBy = string.IsNullOrEmpty(Sort) ? null : Sort,
            FacetSelections = Selected.Count > 0 ? Selected : null,
        };
        ViewData["Keyword"] = Keyword;
        // The header search box keeps a concept or unified search type for the next search
        if (RequestType is RequestTypes.ConceptSearch or RequestTypes.UnifiedSearch) ViewData["RequestType"] = RequestType;

        try
        {
            Result = await hs.Search.SearchAsync(request, vc.Visitor, ct);
        }
        catch (HawkSearchException e) when (e.StatusCode == HttpStatusCode.NotFound || e.StatusCode == HttpStatusCode.BadRequest)
        {
            log.LogWarning(e, "Search failed");
            Error = IsLanding ? "There is no landing page at this address." : "The search could not be run.";
            Response.StatusCode = IsLanding ? 404 : 502;
            return Page();
        }

        // HawkSearch answers an unknown landing page address with an empty result and no page name
        if (IsLanding && Result.Pagination.NofResults == 0 && string.IsNullOrEmpty(Result.Name) && string.IsNullOrEmpty(Result.PageHeading))
        {
            Error = "There is no landing page at this address.";
            Response.StatusCode = 404;
            return Page();
        }

        // A keyword redirect set in the Workbench (e.g. "returns" → the returns page)
        if (!string.IsNullOrEmpty(Result.Redirect.Location)) return Redirect(Result.Redirect.Location!);

        ViewData["Title"] = Result.HeaderTitle is { Length: > 0 } t ? t : Heading;
        ViewData["Description"] = Result.MetaDescription;

        // Tracking: page load, then the search (TypeId 1 for a new search, 2 for facet/sort/page changes)
        try
        {
            await hs.Tracking.PageLoadAsync(vc.Visitor, IsLanding ? PageType.Landing : PageType.Other, page: vc.Page, cancellationToken: ct);
            if (Result.TrackingId is Guid trackingId)
            {
                var refinement = Refinement == 1;
                await hs.Tracking.SearchAsync(vc.Visitor, trackingId, vc.QueryId(newSearch: !refinement), refinement ? SearchType.Refinement : SearchType.Initial, vc.Page, ct);
            }
        }
        catch (Exception e)
        {
            log.LogWarning(e, "HawkSearch tracking failed");
        }
        return Page();
    }

    // ---- Address helpers (refinement links carry r=1) ----

    public string Link(Dictionary<string, List<string>>? facets = null, string? sort = null, int? page = null, string? keyword = null, bool refinement = true, bool keepSort = true, string? requestType = "")
    {
        var q = new List<string>();
        var kw = keyword ?? Keyword;
        // requestType: "" keeps the current search type, null switches to a keyword search
        var type = requestType == "" ? RequestType : requestType;
        var keepImage = type == RequestTypes.ImageSearch && HasImage && keyword == null;
        if (!IsLanding && kw != null && !keepImage) q.Add("q=" + Uri.EscapeDataString(kw));
        if (type != null) q.Add("requestType=" + type);
        if (keepImage) q.Add("img=" + ImageId);
        foreach (var (field, values) in facets ?? Selected)
            foreach (var v in values) q.Add($"f.{Uri.EscapeDataString(field)}={Uri.EscapeDataString(v)}");
        var s = sort ?? (keepSort ? Sort : null);
        if (!string.IsNullOrEmpty(s)) q.Add("sort=" + Uri.EscapeDataString(s));
        if (Size is > 0) q.Add("size=" + Size);
        if (page is > 1) q.Add("pg=" + page);
        if (refinement) q.Add("r=1");
        return Request.Path + (q.Count > 0 ? "?" + string.Join("&", q) : "");
    }

    public string Toggle(string field, string value)
    {
        var copy = Selected.ToDictionary(kv => kv.Key, kv => kv.Value.ToList(), StringComparer.OrdinalIgnoreCase);
        if (!copy.TryGetValue(field, out var list)) copy[field] = list = new List<string>();
        if (!list.Remove(value)) list.Add(value);
        if (list.Count == 0) copy.Remove(field);
        return Link(copy);
    }

    public string PageUrl(int page) => Link(page: page);

    public string SortUrl(string? value) => Link(sort: value ?? "", keepSort: false);

    public string ClearUrl() => Link(new Dictionary<string, List<string>>());

    /// <summary>The same keyword as another search type (a new search: facets and sorting start again).</summary>
    public string TypeUrl(string? type) => Link(new Dictionary<string, List<string>>(), keyword: Keyword ?? "", refinement: false, keepSort: false, requestType: type);

    /// <summary>Prices as money ("6.4" → "6.40").</summary>
    public static string Money(string price)
        => decimal.TryParse(price, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) : price;

    /// <summary>Click-tracking link for a result: /go records the click, then redirects to the product.</summary>
    public string ResultLink(SearchResult r, int indexOnPage)
    {
        var p = Result!.Pagination;
        var position = indexOnPage + 1 + p.MaxPerPage * (Math.Max(p.CurrentPage, 1) - 1);
        var url = r.Document.GetValue("url") ?? "";
        return $"/go?u={Uri.EscapeDataString(url)}&id={Uri.EscapeDataString(r.DocId)}&t={Result.TrackingId}&p={position}";
    }
}
