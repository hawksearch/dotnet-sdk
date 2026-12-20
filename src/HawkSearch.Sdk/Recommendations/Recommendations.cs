using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using HawkSearch.Sdk.Internal;

namespace HawkSearch.Sdk.Recommendations
{
    /// <summary>Recommendation widgets (POST /api/recommendation/v2/getwidgetitems on the recs host).</summary>
    public class RecommendationsClient
    {
        private readonly Transport transport;

        internal RecommendationsClient(Transport transport) => this.transport = transport;

        /// <summary>
        /// Items for one or more widgets. <paramref name="uniqueId"/> is the product the page shows (for "related
        /// items" models); leave it null on pages without a product.
        /// </summary>
        public async Task<RecommendationsResponse> GetWidgetItemsAsync(IEnumerable<Guid> widgetGuids, string? uniqueId = null, HawkSearchVisitor? visitor = null,
            RecommendationsRequest? options = null, CancellationToken cancellationToken = default)
        {
            var request = options ?? new RecommendationsRequest();
            request.WidgetUids = widgetGuids.Select(g => new WidgetUid { WidgetGuid = g, UniqueId = uniqueId }).ToList();
            if (uniqueId != null && request.UniqueId == null) request.UniqueId = uniqueId;
            var body = Body.WithClient(request, transport.Options.ClientGuid, visitor, visitorKey: "visitorId");
            body.Remove("ClientGuid");
            body["clientGuid"] = transport.Options.ClientGuid;
            var response = await transport.PostAsync<RecommendationsResponse>("recs", "api/recommendation/v2/getwidgetitems", body, visitor, apiKey: false, cancellationToken).ConfigureAwait(false);
            if (response != null && !response.IsSuccess)
                throw new HawkSearchException("HawkSearch could not load the recommendation widget(s): " + (response.Extra != null && response.Extra.TryGetValue("message", out var m) ? m.ToString() : "isSuccess is false"));
            return response ?? new RecommendationsResponse();
        }

        /// <summary>Items for one widget.</summary>
        public async Task<RecommendationWidget?> GetWidgetAsync(Guid widgetGuid, string? uniqueId = null, HawkSearchVisitor? visitor = null, CancellationToken cancellationToken = default)
        {
            var r = await GetWidgetItemsAsync(new[] { widgetGuid }, uniqueId, visitor, null, cancellationToken).ConfigureAwait(false);
            return r.WidgetItems.FirstOrDefault(w => w.WidgetGuid == widgetGuid) ?? r.WidgetItems.FirstOrDefault();
        }
    }

    /// <summary>Optional settings for a recommendations call.</summary>
    public class RecommendationsRequest
    {
        /// <summary>The widgets (set by the SDK).</summary>
        [JsonPropertyName("widgetUids")] public List<WidgetUid> WidgetUids { get; set; } = new List<WidgetUid>();
        /// <summary>The product the page shows.</summary>
        [JsonPropertyName("uniqueId")] public string? UniqueId { get; set; }
        /// <summary>The landing page the widget is on.</summary>
        [JsonPropertyName("landingPageUrl")] public string? LandingPageUrl { get; set; }
        /// <summary>Context values for the widget's rules.</summary>
        [JsonPropertyName("contextProperties")] public Dictionary<string, string>? ContextProperties { get; set; }
        /// <summary>Custom values for visitor-targeting rules.</summary>
        [JsonPropertyName("customProperties")] public Dictionary<string, string>? CustomProperties { get; set; }
        /// <summary>Ask HawkSearch for ready-made HTML too.</summary>
        [JsonPropertyName("renderHTML")] public bool? RenderHtml { get; set; }
        /// <summary>Show preview (unpublished) widgets.</summary>
        [JsonPropertyName("enablePreview")] public bool? EnablePreview { get; set; }
    }

    /// <summary>A widget to load.</summary>
    public class WidgetUid
    {
        /// <summary>The widget's GUID (Workbench › Recommendations › Widgets).</summary>
        [JsonPropertyName("widgetGuid")] public Guid WidgetGuid { get; set; }
        /// <summary>The product the page shows.</summary>
        [JsonPropertyName("uniqueId")] public string? UniqueId { get; set; }
    }

    /// <summary>HawkSearch's answer.</summary>
    public class RecommendationsResponse
    {
        /// <summary>False when the call failed.</summary>
        [JsonPropertyName("isSuccess")] public bool IsSuccess { get; set; } = true;
        /// <summary>Id of this request: send it with recommendation click events.</summary>
        [JsonPropertyName("requestId")] public string? RequestId { get; set; }
        /// <summary>The widgets.</summary>
        [JsonPropertyName("widgetItems")] public List<RecommendationWidget> WidgetItems { get; set; } = new List<RecommendationWidget>();
        /// <summary>Everything else HawkSearch sent.</summary>
        [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }
    }

    /// <summary>One widget and its items.</summary>
    public class RecommendationWidget
    {
        /// <summary>Widget GUID.</summary>
        [JsonPropertyName("widgetGuid")] public Guid WidgetGuid { get; set; }
        /// <summary>Widget name.</summary>
        [JsonPropertyName("widgetName")] public string? WidgetName { get; set; }
        /// <summary>Title to show (HawkSearch spells this property "widgeTitle").</summary>
        [JsonPropertyName("widgeTitle")] public string? Title { get; set; }
        /// <summary>CSS class set in the Workbench.</summary>
        [JsonPropertyName("widgetCssClass")] public string? CssClass { get; set; }
        /// <summary>Shown as a carousel.</summary>
        [JsonPropertyName("isCarousel")] public bool IsCarousel { get; set; }
        /// <summary>Vertical layout.</summary>
        [JsonPropertyName("isVertical")] public bool IsVertical { get; set; }
        /// <summary>Carousel settings.</summary>
        [JsonPropertyName("carouselData")] public JsonElement? CarouselData { get; set; }
        /// <summary>Ready-made HTML (when RenderHtml is on).</summary>
        [JsonPropertyName("html")] public string? Html { get; set; }
        /// <summary>The items.</summary>
        [JsonPropertyName("recommendationItems")] public List<RecommendationItem> Items { get; set; } = new List<RecommendationItem>();
    }

    /// <summary>A recommended item.</summary>
    public class RecommendationItem
    {
        /// <summary>The item's id (your primary key).</summary>
        [JsonPropertyName("id")] public string? Id { get; set; }
        /// <summary>Position in the widget, from 1 (send it with click events).</summary>
        [JsonPropertyName("itemIndex")] public int ItemIndex { get; set; }
        /// <summary>Name (filled when the engine maps it; otherwise read <see cref="Custom"/>).</summary>
        [JsonPropertyName("itemName")] public string? ItemName { get; set; }
        /// <summary>Link.</summary>
        [JsonPropertyName("url")] public string? Url { get; set; }
        /// <summary>Image.</summary>
        [JsonPropertyName("imageUrl")] public string? ImageUrl { get; set; }
        /// <summary>Price.</summary>
        [JsonPropertyName("price")] public string? Price { get; set; }
        /// <summary>Sale price.</summary>
        [JsonPropertyName("salePrice")] public string? SalePrice { get; set; }
        /// <summary>SKU.</summary>
        [JsonPropertyName("sku")] public string? Sku { get; set; }
        /// <summary>Brand.</summary>
        [JsonPropertyName("brand")] public string? Brand { get; set; }
        /// <summary>The model that picked this item, e.g. "Featured Items".</summary>
        [JsonPropertyName("modelName")] public string? ModelName { get; set; }
        /// <summary>The item's index fields (field → values).</summary>
        [JsonPropertyName("customDict")] public Dictionary<string, JsonElement>? CustomDict { get; set; }
        /// <summary>Custom fields set on the widget.</summary>
        [JsonPropertyName("custom")] public Dictionary<string, JsonElement>? Custom { get; set; }
        /// <summary>Everything else HawkSearch sent.</summary>
        [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }

        /// <summary>The first value of an index field (from customDict, then custom).</summary>
        public string? GetField(string field)
        {
            foreach (var dict in new[] { CustomDict, Custom })
            {
                if (dict == null) continue;
                foreach (var kv in dict)
                {
                    if (!string.Equals(kv.Key, field, StringComparison.OrdinalIgnoreCase)) continue;
                    var el = kv.Value;
                    if (el.ValueKind == JsonValueKind.Array) el = el.EnumerateArray().FirstOrDefault();
                    if (el.ValueKind == JsonValueKind.String) return el.GetString();
                    if (el.ValueKind != JsonValueKind.Undefined && el.ValueKind != JsonValueKind.Null) return el.GetRawText();
                }
            }
            return null;
        }
    }
}
