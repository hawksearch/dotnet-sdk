using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using HawkSearch.Sdk.Internal;

namespace HawkSearch.Sdk.Tracking
{
    /// <summary>Page types for the page load event.</summary>
    public enum PageType
    {
        /// <summary>Product (item detail) page: pass the product's unique id.</summary>
        Item = 1,
        /// <summary>Landing page.</summary>
        Landing = 2,
        /// <summary>Shopping cart.</summary>
        Cart = 3,
        /// <summary>Order confirmation.</summary>
        Order = 4,
        /// <summary>Any other page.</summary>
        Other = 5,
    }

    /// <summary>Search event type.</summary>
    public enum SearchType
    {
        /// <summary>A new search (new keyword, or the page reloaded).</summary>
        Initial = 1,
        /// <summary>The same search refined: a facet, sort or page change.</summary>
        Refinement = 2,
    }

    /// <summary>Which autocomplete section was clicked.</summary>
    public enum SuggestType
    {
        /// <summary>Popular searches.</summary>
        PopularSearches = 1,
        /// <summary>Categories.</summary>
        TopCategories = 2,
        /// <summary>Products.</summary>
        TopProductMatches = 3,
        /// <summary>Content.</summary>
        TopContentMatches = 4,
    }

    /// <summary>The page an event happened on (optional on every event).</summary>
    public class PageInfo
    {
        /// <summary>Path of the page, e.g. "/search".</summary>
        public string? RequestPath { get; set; }
        /// <summary>Query string of the page, without the "?".</summary>
        public string? QueryString { get; set; }
    }

    /// <summary>A cart line for add-to-cart events.</summary>
    public class CartItem
    {
        /// <summary>The product's unique id (your primary key field).</summary>
        public string UniqueId { get; set; } = "";
        /// <summary>Price of one item.</summary>
        public decimal Price { get; set; }
        /// <summary>Quantity.</summary>
        public int Quantity { get; set; } = 1;
        /// <summary>ISO currency, e.g. "USD".</summary>
        public string Currency { get; set; } = "USD";
    }

    /// <summary>An order line for the sale event.</summary>
    public class SaleItem
    {
        /// <summary>The product's unique id.</summary>
        public string UniqueId { get; set; } = "";
        /// <summary>Price of one item.</summary>
        public decimal ItemPrice { get; set; }
        /// <summary>Quantity sold.</summary>
        public int Quantity { get; set; } = 1;
    }

    /// <summary>
    /// HawkSearch event tracking (POST /api/trackevent on the tracking host), for reports, recommendations and AI
    /// ranking. Every event needs a visitor with <see cref="HawkSearchVisitor.VisitorId"/> and
    /// <see cref="HawkSearchVisitor.VisitId"/> (keep them in cookies). Note: the tracking service answers 200 even for
    /// an invalid Client GUID, so a successful call does not prove the event was recorded: check the Workbench's
    /// tracking preview.
    /// </summary>
    public class TrackingClient
    {
        private readonly Transport transport;

        internal TrackingClient(Transport transport) => this.transport = transport;

        /// <summary>A page was viewed. For product pages use <see cref="PageType.Item"/> and pass the product's unique id.</summary>
        public Task PageLoadAsync(HawkSearchVisitor visitor, PageType pageType, string? uniqueId = null, PageInfo? page = null, CancellationToken cancellationToken = default)
        {
            if (pageType == PageType.Item && string.IsNullOrWhiteSpace(uniqueId)) throw new ArgumentException("A product page load needs the product's unique id.", nameof(uniqueId));
            return SendAsync(1, visitor, new Dictionary<string, object?>
            {
                ["PageTypeId"] = (int)pageType,
                ["RequestPath"] = page?.RequestPath ?? "/",
                ["Qs"] = page?.QueryString ?? "",
                ["UniqueId"] = uniqueId,
            }, cancellationToken);
        }

        /// <summary>
        /// A search was shown. Use <see cref="SearchType.Initial"/> with a new <paramref name="queryId"/> for a new
        /// keyword, and <see cref="SearchType.Refinement"/> with the same queryId for facet, sort and page changes.
        /// <paramref name="trackingId"/> comes from the search response.
        /// </summary>
        public Task SearchAsync(HawkSearchVisitor visitor, Guid trackingId, Guid queryId, SearchType type, PageInfo? page = null, CancellationToken cancellationToken = default)
        {
            if (trackingId == Guid.Empty) throw new ArgumentException("Use the TrackingId from the search response.", nameof(trackingId));
            return SendAsync(2, visitor, new Dictionary<string, object?>
            {
                ["TrackingId"] = trackingId.ToString(),
                ["QueryId"] = queryId.ToString(),
                ["TypeId"] = (int)type,
                ["RemoteAddr"] = visitor.IpAddress,
                ["RequestPath"] = page?.RequestPath,
                ["Qs"] = page?.QueryString,
            }, cancellationToken);
        }

        /// <summary>
        /// A search result was clicked. <paramref name="position"/> counts from 1 across pages:
        /// position on the page + page size × (page − 1).
        /// </summary>
        public Task ClickAsync(HawkSearchVisitor visitor, Guid trackingId, string uniqueId, int position, string? url = null, PageInfo? page = null, CancellationToken cancellationToken = default)
        {
            if (trackingId == Guid.Empty) throw new ArgumentException("Use the TrackingId from the search response.", nameof(trackingId));
            if (string.IsNullOrWhiteSpace(uniqueId)) throw new ArgumentException("The clicked item's unique id is required.", nameof(uniqueId));
            return SendAsync(3, visitor, new Dictionary<string, object?>
            {
                ["TrackingId"] = trackingId.ToString(),
                ["UniqueId"] = uniqueId,
                ["ElementNo"] = position,
                ["Mlt"] = false,
                ["Url"] = url,
                ["RequestPath"] = page?.RequestPath,
                ["Qs"] = page?.QueryString,
            }, cancellationToken);
        }

        /// <summary>One product was added to the cart.</summary>
        public Task AddToCartAsync(HawkSearchVisitor visitor, CartItem item, CancellationToken cancellationToken = default)
        {
            if (item == null || string.IsNullOrWhiteSpace(item.UniqueId)) throw new ArgumentException("The item's unique id is required.", nameof(item));
            return SendAsync(4, visitor, new Dictionary<string, object?>
            {
                ["UniqueId"] = item.UniqueId,
                ["Price"] = item.Price,
                ["Quantity"] = item.Quantity,
                ["Currency"] = item.Currency,
            }, cancellationToken);
        }

        /// <summary>Several products were added to the cart in one action.</summary>
        public Task AddToCartMultipleAsync(HawkSearchVisitor visitor, IEnumerable<CartItem> items, CancellationToken cancellationToken = default)
        {
            var list = items?.ToList() ?? throw new ArgumentNullException(nameof(items));
            if (list.Count == 0) throw new ArgumentException("At least one item is required.", nameof(items));
            return SendAsync(14, visitor, new Dictionary<string, object?>
            {
                ["ItemsList"] = list.Select(i => new Dictionary<string, object?>
                {
                    ["UniqueId"] = i.UniqueId,
                    ["Price"] = i.Price,
                    ["Quantity"] = i.Quantity,
                    ["Currency"] = i.Currency,
                }).ToList(),
            }, cancellationToken);
        }

        /// <summary>An order was placed (send it once, from the order confirmation).</summary>
        public Task SaleAsync(HawkSearchVisitor visitor, string orderNo, IEnumerable<SaleItem> items, decimal total, decimal? subTotal = null, decimal? tax = null, string? currency = null, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(orderNo)) throw new ArgumentException("The order number is required.", nameof(orderNo));
            var list = items?.ToList() ?? throw new ArgumentNullException(nameof(items));
            return SendAsync(6, visitor, new Dictionary<string, object?>
            {
                ["OrderNo"] = orderNo,
                ["ItemList"] = list.Select(i => new Dictionary<string, object?>
                {
                    ["UniqueId"] = i.UniqueId,
                    ["ItemPrice"] = i.ItemPrice,
                    ["Quantity"] = i.Quantity,
                }).ToList(),
                ["Total"] = total,
                ["SubTotal"] = subTotal,
                ["Tax"] = tax,
                ["Currency"] = currency,
            }, cancellationToken);
        }

        /// <summary>A visitor rated a product (1 to 5).</summary>
        public Task RateAsync(HawkSearchVisitor visitor, string uniqueId, decimal value, CancellationToken cancellationToken = default)
        {
            if (value < 1 || value > 5) throw new ArgumentOutOfRangeException(nameof(value), "Ratings are between 1 and 5.");
            return SendAsync(5, visitor, new Dictionary<string, object?> { ["UniqueId"] = uniqueId, ["Value"] = value }, cancellationToken);
        }

        /// <summary>A banner was clicked.</summary>
        public Task BannerClickAsync(HawkSearchVisitor visitor, Guid trackingId, int bannerId, int? campaignId = null, CancellationToken cancellationToken = default)
            => SendAsync(7, visitor, new Dictionary<string, object?> { ["TrackingId"] = trackingId.ToString(), ["BannerId"] = bannerId, ["CampaignId"] = campaignId }, cancellationToken);

        /// <summary>A banner was shown.</summary>
        public Task BannerImpressionAsync(HawkSearchVisitor visitor, Guid trackingId, int bannerId, int? campaignId = null, CancellationToken cancellationToken = default)
            => SendAsync(8, visitor, new Dictionary<string, object?> { ["TrackingId"] = trackingId.ToString(), ["BannerId"] = bannerId, ["CampaignId"] = campaignId }, cancellationToken);

        /// <summary>
        /// A recommendation was clicked. <paramref name="requestId"/> is <c>RecommendationsResponse.RequestId</c>,
        /// <paramref name="itemIndex"/> the item's <c>ItemIndex</c>.
        /// </summary>
        public Task RecommendationClickAsync(HawkSearchVisitor visitor, Guid widgetGuid, string uniqueId, string requestId, int? itemIndex = null, CancellationToken cancellationToken = default)
            => SendAsync(10, visitor, new Dictionary<string, object?>
            {
                ["WidgetGuid"] = widgetGuid.ToString(),
                ["UniqueId"] = uniqueId,
                ["RequestId"] = requestId,
                ["ItemIndex"] = itemIndex,
            }, cancellationToken);

        /// <summary>
        /// An autocomplete suggestion was clicked. <paramref name="keyword"/> is what the visitor had typed: the
        /// Tracking API rejects this event without one, so for Instant Engage clicks (nothing typed) use
        /// <see cref="AutocompleteTrendingItemClickAsync"/> or <see cref="AutocompleteTrendingCategoryClickAsync"/>.
        /// </summary>
        public Task AutocompleteClickAsync(HawkSearchVisitor visitor, string keyword, SuggestType suggestType, string name, string url, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(keyword)) throw new ArgumentException("The typed keyword is required (Instant Engage clicks have their own events).", nameof(keyword));
            return SendAsync(11, visitor, new Dictionary<string, object?>
            {
                ["Keyword"] = keyword,
                ["Name"] = name,
                ["SuggestType"] = (int)suggestType,
                ["Url"] = url,
            }, cancellationToken);
        }

        /// <summary>
        /// Instant Engage: a trending product was clicked (event 18). <paramref name="itemId"/> is its unique id:
        /// <c>AutocompleteItem.GetItemId()</c>.
        /// </summary>
        public Task AutocompleteTrendingItemClickAsync(HawkSearchVisitor visitor, string itemId, string url, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(itemId)) throw new ArgumentException("The item's unique id is required.", nameof(itemId));
            return SendAsync(18, visitor, new Dictionary<string, object?> { ["ItemId"] = itemId, ["Url"] = url }, cancellationToken);
        }

        /// <summary>
        /// Instant Engage: a trending category was clicked (event 17). <paramref name="field"/> and
        /// <paramref name="value"/> are the category's FieldQSName and FieldQSValue.
        /// </summary>
        public Task AutocompleteTrendingCategoryClickAsync(HawkSearchVisitor visitor, string field, string value, string url, CancellationToken cancellationToken = default)
            => SendAsync(17, visitor, new Dictionary<string, object?> { ["Field"] = field, ["Value"] = value, ["Url"] = url }, cancellationToken);

        /// <summary>
        /// Links the visitor to a signed-in customer (PUT /api/identify). Server only: this call needs the API key.
        /// </summary>
        public async Task IdentifyAsync(HawkSearchVisitor visitor, string userId, CancellationToken cancellationToken = default)
        {
            RequireIds(visitor);
            if (string.IsNullOrWhiteSpace(userId)) throw new ArgumentException("The customer's id is required.", nameof(userId));
            var body = new Dictionary<string, object?> { ["userId"] = userId, ["visitId"] = visitor.VisitId.ToString(), ["visitorId"] = visitor.VisitorId.ToString() };
            await transport.SendAsync<string>(HttpMethod.Put, "tracking", "api/identify", body, visitor, apiKey: true, cancellationToken, null).ConfigureAwait(false);
        }

        /// <summary>Sends any event type: the event data is serialised to JSON and Base64-encoded, as the API expects.</summary>
        public async Task SendAsync(int eventType, HawkSearchVisitor visitor, IDictionary<string, object?> eventData, CancellationToken cancellationToken = default, IDictionary<string, string>? customDictionary = null)
        {
            RequireIds(visitor);
            var data = eventData.Where(kv => kv.Value != null).ToDictionary(kv => kv.Key, kv => kv.Value);
            var body = new Dictionary<string, object?>
            {
                ["ClientGuid"] = transport.Options.ClientGuid,
                ["VisitId"] = visitor.VisitId.ToString(),
                ["VisitorId"] = visitor.VisitorId.ToString(),
                ["EventType"] = eventType,
                ["EventData"] = EncodeEventData(data),
            };
            if (customDictionary != null && customDictionary.Count > 0) body["CustomDictionary"] = customDictionary;
            await transport.PostAsync<string>("tracking", "api/trackevent", body, visitor, apiKey: false, cancellationToken).ConfigureAwait(false);
        }

        internal static string EncodeEventData(IDictionary<string, object?> data)
            => Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(data, Transport.Json)));

        private static void RequireIds(HawkSearchVisitor visitor)
        {
            if (visitor == null) throw new ArgumentNullException(nameof(visitor));
            if (visitor.VisitorId == null || visitor.VisitId == null)
                throw new ArgumentException("Tracking needs the visitor's VisitorId and VisitId (keep them in cookies; see HawkSearchVisitor.CreateNew).", nameof(visitor));
        }
    }
}
