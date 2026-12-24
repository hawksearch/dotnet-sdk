using System;
using System.Threading;
using System.Threading.Tasks;
using HawkSearch.Sdk.Internal;

namespace HawkSearch.Sdk.Search
{
    /// <summary>Search and autocomplete (Client GUID only: no API key).</summary>
    public class SearchClient
    {
        private readonly Transport transport;

        internal SearchClient(Transport transport) => this.transport = transport;

        /// <summary>
        /// Runs a search or loads a landing page. Pass the <paramref name="visitor"/> when the search is made for a
        /// site visitor: HawkSearch requires their IP address and User-Agent.
        /// </summary>
        public Task<SearchResponse> SearchAsync(SearchRequest request, HawkSearchVisitor? visitor = null, CancellationToken cancellationToken = default)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            if (request.MaxPerPage is int size && size <= 0) throw new ArgumentOutOfRangeException(nameof(request), "MaxPerPage must be positive (0 returns no results). Leave it null for the engine's default.");
            if (request.PageNo is int page && page < 1) throw new ArgumentOutOfRangeException(nameof(request), "PageNo starts at 1.");
            // HawkSearch ignores an image without RequestType ImageSearch and runs an ordinary search
            if (!string.IsNullOrEmpty(request.ImageData) && !string.Equals(request.RequestType, RequestTypes.ImageSearch, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("ImageData needs RequestType = RequestTypes.ImageSearch.", nameof(request));
            var body = Body.WithClient(request, transport.Options.ClientGuid, visitor);
            return transport.PostAsync<SearchResponse>("searchapi", "api/v2/search", body, visitor, apiKey: false, cancellationToken);
        }

        /// <summary>Shortcut: searches a keyword (page 1, engine defaults).</summary>
        public Task<SearchResponse> SearchAsync(string keyword, HawkSearchVisitor? visitor = null, CancellationToken cancellationToken = default)
            => SearchAsync(new SearchRequest { Keyword = keyword }, visitor, cancellationToken);

        /// <summary>Suggestions for what the visitor has typed so far.</summary>
        public Task<AutocompleteResponse> AutocompleteAsync(AutocompleteRequest request, HawkSearchVisitor? visitor = null, CancellationToken cancellationToken = default)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            var body = Body.WithClient(request, transport.Options.ClientGuid, visitor);
            return transport.PostAsync<AutocompleteResponse>("searchapi", "api/v2/autocomplete", body, visitor, apiKey: false, cancellationToken);
        }

        /// <summary>Shortcut: suggestions for a partial keyword, with full documents.</summary>
        public Task<AutocompleteResponse> AutocompleteAsync(string keyword, HawkSearchVisitor? visitor = null, CancellationToken cancellationToken = default)
            => AutocompleteAsync(new AutocompleteRequest { Keyword = keyword }, visitor, cancellationToken);

        /// <summary>
        /// Instant Engage: suggestions before the visitor types (autocomplete with an empty keyword). With Instant
        /// Engage on, the engine answers with trending products, popular searches and trending categories
        /// (<see cref="AutocompleteResponse.IsInstantEngage"/>). With it off, the answer is an error or simply the
        /// first items in the index.
        /// </summary>
        public Task<AutocompleteResponse> InstantEngageAsync(HawkSearchVisitor? visitor = null, CancellationToken cancellationToken = default)
            => AutocompleteAsync(new AutocompleteRequest { Keyword = "" }, visitor, cancellationToken);
    }
}
