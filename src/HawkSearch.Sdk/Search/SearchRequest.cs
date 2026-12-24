using System;
using System.Collections.Generic;

namespace HawkSearch.Sdk.Search
{
    /// <summary>
    /// A search (POST /api/v2/search). Set <see cref="Keyword"/> for a keyword search or <see cref="CustomUrl"/> for a
    /// landing page. Anything left null is not sent, so HawkSearch applies the engine's own settings (page size,
    /// sorting, merchandising rules).
    /// </summary>
    public class SearchRequest
    {
        /// <summary>The search term. Empty or null searches everything.</summary>
        public string? Keyword { get; set; }

        /// <summary>A landing page's custom URL, e.g. "/lighting/" (include the slashes exactly as set in the Workbench).</summary>
        public string? CustomUrl { get; set; }

        /// <summary>Page number, starting at 1.</summary>
        public int? PageNo { get; set; }

        /// <summary>
        /// Results per page. Leave null for the engine's default. HawkSearch only accepts the sizes in the engine's
        /// pagination set (see <see cref="Pagination.Items"/>, e.g. 24/48/96) and uses the default for any other value.
        /// </summary>
        public int? MaxPerPage { get; set; }

        /// <summary>Sort option value, as returned in <see cref="SearchResponse.Sorting"/> (e.g. "score").</summary>
        public string? SortBy { get; set; }

        /// <summary>Selected facet values: facet field (or ParamName) → values, e.g. ["category"] = ["Lighting"].</summary>
        public Dictionary<string, List<string>>? FacetSelections { get; set; }

        /// <summary>
        /// Smart Search: how the keyword is searched. One of <see cref="RequestTypes"/>: DefaultSearch (keywords, the
        /// default), ConceptSearch (by meaning: "something to light a parking lot at night"), UnifiedSearch (keyword and
        /// concept together) or ImageSearch (with <see cref="ImageData"/>, or a <see cref="Keyword"/> describing the
        /// picture). The type must be turned on for the engine.
        /// </summary>
        public string? RequestType { get; set; }

        /// <summary>
        /// Image search: the picture as a data URL ("data:image/jpeg;base64,…"; JPEG, PNG or WebP), with
        /// <see cref="RequestType"/> = <see cref="RequestTypes.ImageSearch"/>. Make it with <see cref="ToImageData"/>.
        /// Keep it small: HawkSearch fails on images above about 3.5 MB of base64 (an HTTP 500, or a 400 that says the
        /// JSON is invalid). A photo shrunk to 1024 pixels as JPEG is about 100–300 KB and searches just as well.
        /// </summary>
        public string? ImageData { get; set; }

        /// <summary>Makes <see cref="ImageData"/> from an image file's bytes, e.g. <c>ToImageData(bytes, "image/png")</c>.</summary>
        public static string ToImageData(byte[] image, string contentType = "image/jpeg")
        {
            if (image == null || image.Length == 0) throw new ArgumentException("The image is empty.", nameof(image));
            if (string.IsNullOrWhiteSpace(contentType) || !contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("contentType must be an image type, e.g. image/jpeg.", nameof(contentType));
            return "data:" + contentType.ToLowerInvariant() + ";base64," + Convert.ToBase64String(image);
        }

        /// <summary>A keyword to search within the current results.</summary>
        public string? SearchWithin { get; set; }

        /// <summary>Use another index than the current one (e.g. to check a new index before switching to it).</summary>
        public string? IndexName { get; set; }

        /// <summary>A custom query in HawkSearch query syntax, e.g. "visibleto.Keyword:\"all\"".</summary>
        public string? Query { get; set; }

        /// <summary>Only return these facets.</summary>
        public List<string>? FacetOverride { get; set; }

        /// <summary>Only return these fields in each document (smaller answers).</summary>
        public List<string>? FieldOverride { get; set; }

        /// <summary>Evaluate this sorting set instead of the one the rules would pick.</summary>
        public string? SortingSetCode { get; set; }

        /// <summary>Evaluate this pagination set instead of the one the rules would pick.</summary>
        public string? PaginationSetCode { get; set; }

        /// <summary>Extra boosts: queries and their weights.</summary>
        public List<BoostQuery>? BoostQueries { get; set; }

        /// <summary>Search the keyword as typed, without spelling correction.</summary>
        public bool? IgnoreSpellcheck { get; set; }

        /// <summary>Turns individual merchandising features on or off. Leave null to use the engine's rules (normal searches).</summary>
        public SmartBar? SmartBar { get; set; }

        /// <summary>Show preview (unpublished) merchandising, as the Workbench preview does.</summary>
        public bool? IsInPreview { get; set; }

        /// <summary>
        /// Visitor data for personalisation and visitor-targeting rules. The SDK fills VisitorId/VisitId from the
        /// <see cref="HawkSearchVisitor"/> you pass, unless you set them here.
        /// </summary>
        public ClientData? ClientData { get; set; }
    }

    /// <summary>The Smart Search types for <see cref="SearchRequest.RequestType"/>.</summary>
    public static class RequestTypes
    {
        /// <summary>Keyword search (the default; you don't need to send it).</summary>
        public const string DefaultSearch = "DefaultSearch";
        /// <summary>Concept search: finds items by meaning, for questions and descriptions.</summary>
        public const string ConceptSearch = "ConceptSearch";
        /// <summary>Unified search: keyword and concept search together.</summary>
        public const string UnifiedSearch = "UnifiedSearch";
        /// <summary>Image search (visual search): by a picture (<see cref="SearchRequest.ImageData"/>) or a description of one (<see cref="SearchRequest.Keyword"/>).</summary>
        public const string ImageSearch = "ImageSearch";
    }

    /// <summary>A query and its boost weight.</summary>
    public class BoostQuery
    {
        /// <summary>HawkSearch query, e.g. "brand:\"Philips\"".</summary>
        public string Query { get; set; } = "";
        /// <summary>Weight.</summary>
        public float Boost { get; set; }
    }

    /// <summary>Switches merchandising features on or off for one search (mainly for previews and testing).</summary>
    public class SmartBar
    {
        /// <summary>Boost and bury rules.</summary>
        public bool? BoostAndBury { get; set; }
        /// <summary>Visibility rules.</summary>
        public bool? VisibilityRules { get; set; }
        /// <summary>Personalized boost.</summary>
        public bool? PersonalizedBoost { get; set; }
        /// <summary>Popularity boost.</summary>
        public bool? PopularityBoost { get; set; }
        /// <summary>Pinned items.</summary>
        public bool? ItemPin { get; set; }
        /// <summary>Popularity boost from sales.</summary>
        public bool? PopularitySalesBoost { get; set; }
        /// <summary>Popularity boost from add-to-cart.</summary>
        public bool? PopularityAdd2CartBoost { get; set; }
        /// <summary>Popularity boost on landing pages.</summary>
        public bool? PopularityLandingPageBoost { get; set; }
        /// <summary>Keyword replacement rules.</summary>
        public bool? KeywordReplacement { get; set; }
        /// <summary>Show rules as they will be on this date.</summary>
        public DateTime? PreviewDate { get; set; }
    }

    /// <summary>Visitor data sent with a search, autocomplete or recommendation request.</summary>
    public class ClientData
    {
        /// <summary>The visitor id (same as tracking).</summary>
        public Guid? VisitorId { get; set; }
        /// <summary>The visit id (same as tracking).</summary>
        public Guid? VisitId { get; set; }
        /// <summary>Custom values for visitor-targeting rules, e.g. ["customergroup"] = "wholesale".</summary>
        public Dictionary<string, string>? Custom { get; set; }
        /// <summary>Custom values with several entries each.</summary>
        public Dictionary<string, List<string>>? ExtendedCustom { get; set; }
        /// <summary>Visitor location for distance sorting.</summary>
        public Coordinate? Origin { get; set; }
        /// <summary>Visitor ZIP code for distance sorting.</summary>
        public string? ZipCode { get; set; }
        /// <summary>Where the request comes from, e.g. "web" or "app".</summary>
        public string? Source { get; set; }
    }

    /// <summary>A latitude/longitude.</summary>
    public class Coordinate
    {
        /// <summary>Latitude.</summary>
        public double Latitude { get; set; }
        /// <summary>Longitude.</summary>
        public double Longitude { get; set; }
    }
}
