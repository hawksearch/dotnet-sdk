using System;
using System.Net.Http;
using HawkSearch.Sdk.Fields;
using HawkSearch.Sdk.Indexing;
using HawkSearch.Sdk.Internal;
using HawkSearch.Sdk.Recommendations;
using HawkSearch.Sdk.Search;
using HawkSearch.Sdk.SmartResponse;
using HawkSearch.Sdk.Tracking;

namespace HawkSearch.Sdk
{
    /// <summary>
    /// Entry point: one client per engine. Thread-safe; create it once and reuse it (or register it with
    /// <c>services.AddHawkSearch(...)</c>).
    /// </summary>
    public class HawkSearchClient
    {
        /// <summary>Creates a client. Pass your own <see cref="HttpClient"/> to control handlers, proxies or retries; otherwise one is created.</summary>
        public HawkSearchClient(HawkSearchOptions options, HttpClient? httpClient = null)
        {
            Options = options ?? throw new ArgumentNullException(nameof(options));
            options.Validate();
            var transport = new Transport(httpClient ?? SharedHttp.Value, options);
            Search = new SearchClient(transport);
            Recommendations = new RecommendationsClient(transport);
            Tracking = new TrackingClient(transport);
            Indexing = new IndexingClient(transport, Search);
            Fields = new FieldsClient(transport);
            SmartResponse = new SmartResponseClient(transport);
        }

        /// <summary>The settings this client uses.</summary>
        public HawkSearchOptions Options { get; }

        /// <summary>Search and autocomplete.</summary>
        public SearchClient Search { get; }

        /// <summary>Recommendation widgets.</summary>
        public RecommendationsClient Recommendations { get; }

        /// <summary>Event tracking.</summary>
        public TrackingClient Tracking { get; }

        /// <summary>Indexing (needs the API key; server only).</summary>
        public IndexingClient Indexing { get; }

        /// <summary>Fields (needs the API key; server only).</summary>
        public FieldsClient Fields { get; }

        /// <summary>Smart Response: an AI answer to a search (needs <see cref="HawkSearchOptions.SmartResponse"/>).</summary>
        public SmartResponseClient SmartResponse { get; }

        /// <summary>The SDK's version.</summary>
        public static string Version => Transport.SdkVersion;

        // One HttpClient for every client created without one: avoids socket exhaustion; timeouts are per request.
        private static readonly Lazy<HttpClient> SharedHttp = new Lazy<HttpClient>(() => new HttpClient { Timeout = System.Threading.Timeout.InfiniteTimeSpan });
    }
}
