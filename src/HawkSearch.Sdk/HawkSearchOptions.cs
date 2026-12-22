using System;

namespace HawkSearch.Sdk
{
    /// <summary>Which HawkSearch environment an engine lives in.</summary>
    public enum HawkSearchEnvironment
    {
        /// <summary>Live engines (Workbench at dashboard-na.hawksearch.com). Hosts have no environment segment.</summary>
        Production,
        /// <summary>Test engines (Workbench at test.hawksearch.net).</summary>
        Test,
        /// <summary>Development engines (Workbench at dev.hawksearch.net).</summary>
        Development,
    }

    /// <summary>
    /// Settings for one HawkSearch engine. Only <see cref="Engine"/> and <see cref="ClientGuid"/> are required; the
    /// API key is only needed for indexing and fields, which must run on a server.
    /// </summary>
    public class HawkSearchOptions
    {
        /// <summary>The engine name: the first part of your vanity hosts (in the Workbench, or ask HawkSearch Support).</summary>
        public string Engine { get; set; } = "";

        /// <summary>The engine's Client GUID (tracking key). Sent as the X-HawkSearch-ClientGuid header on every request.</summary>
        public string ClientGuid { get; set; } = "";

        /// <summary>Production (default), Test or Development.</summary>
        public HawkSearchEnvironment Environment { get; set; } = HawkSearchEnvironment.Production;

        /// <summary>Region code of the vanity hosts: "na" (North America, default) or "asia".</summary>
        public string Region { get; set; } = "na";

        /// <summary>
        /// The engine's API key, for indexing and fields only. Keep it on the server: never put it in a page,
        /// a browser bundle or a public setting.
        /// </summary>
        public string? ApiKey { get; set; }

        /// <summary>
        /// User-Agent sent when a call has no visitor (indexing, fields, background jobs), e.g. "MyStore/2.1".
        /// The SDK appends its own name and version.
        /// </summary>
        public string? ApplicationName { get; set; }

        /// <summary>Overrides the search host (default https://{engine}.{env.}searchapi-{region}.hawksearch.com).</summary>
        public Uri? SearchUrl { get; set; }
        /// <summary>Overrides the indexing host (default https://{engine}.{env.}index-{region}.hawksearch.com).</summary>
        public Uri? IndexingUrl { get; set; }
        /// <summary>Overrides the tracking host (default https://{engine}.{env.}tracking-{region}.hawksearch.com).</summary>
        public Uri? TrackingUrl { get; set; }
        /// <summary>Overrides the recommendations host (default https://{engine}.{env.}recs-{region}.hawksearch.com).</summary>
        public Uri? RecommendationsUrl { get; set; }
        /// <summary>Overrides the dashboard host (default https://{engine}.{env.}dashboard-{region}.hawksearch.com).</summary>
        public Uri? DashboardUrl { get; set; }

        /// <summary>Smart Response settings (agent and account). Only needed for <c>client.SmartResponse</c>.</summary>
        public SmartResponse.SmartResponseOptions? SmartResponse { get; set; }

        /// <summary>Most documents sent in one indexing call (HawkSearch accepts up to 125).</summary>
        public int IndexingBatchSize { get; set; } = 125;

        /// <summary>Largest indexing request body, in bytes (default 4 MB). Batches are split to stay under it.</summary>
        public int IndexingBatchBytes { get; set; } = 4 * 1024 * 1024;

        /// <summary>Timeout for one request (default 100 seconds; rebuild calls can take minutes on large indexes).</summary>
        public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(100);

        internal Uri HostFor(string service)
        {
            Uri? custom = service switch
            {
                "searchapi" => SearchUrl,
                "index" => IndexingUrl,
                "tracking" => TrackingUrl,
                "recs" => RecommendationsUrl,
                "dashboard" => DashboardUrl,
                _ => null,
            };
            if (custom != null) return custom;
            if (string.IsNullOrWhiteSpace(Engine)) throw new InvalidOperationException("HawkSearchOptions.Engine is required (or set the service URL yourself).");
            var env = Environment switch
            {
                HawkSearchEnvironment.Test => "test.",
                HawkSearchEnvironment.Development => "dev.",
                _ => "",
            };
            return new Uri($"https://{Engine.Trim().ToLowerInvariant()}.{env}{service}-{Region.Trim().ToLowerInvariant()}.hawksearch.com/");
        }

        internal void Validate()
        {
            if (string.IsNullOrWhiteSpace(ClientGuid)) throw new InvalidOperationException("HawkSearchOptions.ClientGuid is required.");
            if (IndexingBatchSize < 1) throw new InvalidOperationException("IndexingBatchSize must be at least 1.");
            if (IndexingBatchBytes < 1024) throw new InvalidOperationException("IndexingBatchBytes must be at least 1 KB.");
        }
    }
}
