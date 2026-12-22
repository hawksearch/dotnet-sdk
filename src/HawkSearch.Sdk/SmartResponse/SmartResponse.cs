using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using HawkSearch.Sdk.Internal;
using HawkSearch.Sdk.Search;

namespace HawkSearch.Sdk.SmartResponse
{
    /// <summary>
    /// Smart Response: an AI answer to a search, from the HawkSearch assistant service
    /// (POST {ApiUrl}/invocations with action "smartResponse"). Needs <see cref="HawkSearchOptions.SmartResponse"/>.
    /// </summary>
    public class SmartResponseClient
    {
        private readonly Transport transport;

        internal SmartResponseClient(Transport transport) => this.transport = transport;

        /// <summary>
        /// The whole answer to <paramref name="query"/> (the visitor's keyword). Takes a few seconds: for a page,
        /// prefer <see cref="O:HawkSearch.Sdk.SmartResponse.SmartResponseClient.StreamAsync"/> and show the answer as it's written, after the results.
        /// <see cref="SmartResponseAnswer.Recommendation"/> is empty when the search finds nothing.
        /// </summary>
        public Task<SmartResponseAnswer> AskAsync(string query, CancellationToken cancellationToken = default)
            => AskAsync(query, null, cancellationToken);

        /// <summary>
        /// The whole answer to the search the visitor sees: <paramref name="searchRequest"/> is that search (facets,
        /// search within…), so the answer only uses items that match it. Pass the same request you gave
        /// <c>Search.SearchAsync</c>; the page number and sort are left out.
        /// </summary>
        public async Task<SmartResponseAnswer> AskAsync(string query, SearchRequest? searchRequest, CancellationToken cancellationToken = default)
        {
            var answer = await transport.PostToAsync<SmartResponseAnswer>(Endpoint(), Body(query, stream: false, searchRequest), cancellationToken).ConfigureAwait(false);
            return answer ?? new SmartResponseAnswer();
        }

        /// <summary>
        /// The answer to <paramref name="query"/> as it's written: <see cref="SmartResponseUpdateKind.Text"/> updates
        /// (a few words each), then one <see cref="SmartResponseUpdateKind.Results"/> update (the items the answer is
        /// about), then <see cref="SmartResponseUpdateKind.Done"/>.
        /// </summary>
        public IAsyncEnumerable<SmartResponseUpdate> StreamAsync(string query, CancellationToken cancellationToken = default)
            => StreamAsync(query, null, cancellationToken);

        /// <summary>
        /// The answer to the search the visitor sees, as it's written. <paramref name="searchRequest"/> is that search
        /// (facets, search within…): see <see cref="AskAsync(string, SearchRequest?, CancellationToken)"/>.
        /// </summary>
        public async IAsyncEnumerable<SmartResponseUpdate> StreamAsync(string query, SearchRequest? searchRequest, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            using var response = await transport.PostStreamAsync(Endpoint(), Body(query, stream: true, searchRequest), cancellationToken).ConfigureAwait(false);
            using var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            var answer = new StringBuilder();
            string? eventName = null;
            var data = new StringBuilder();
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var line = await reader.ReadLineAsync().ConfigureAwait(false);
                if (line != null && line.Length > 0)
                {
                    // Server-sent events: "event: name" and "data: {json}" lines, a blank line after each event
                    if (line.StartsWith("event:", StringComparison.Ordinal)) eventName = line.Substring(6).Trim();
                    else if (line.StartsWith("data:", StringComparison.Ordinal)) data.Append(data.Length > 0 ? "\n" : "").Append(line.Substring(5).Trim());
                    continue;
                }
                if (data.Length > 0)
                {
                    var update = Read(eventName, data.ToString(), answer);
                    data.Clear();
                    eventName = null;
                    if (update != null) yield return update;
                    if (update?.Kind == SmartResponseUpdateKind.Done) yield break;
                }
                if (line == null) yield break;
            }
        }

        private static SmartResponseUpdate? Read(string? eventName, string json, StringBuilder answer)
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            switch (eventName)
            {
                case "text":
                    var delta = root.TryGetProperty("delta", out var d) ? d.GetString() ?? "" : "";
                    answer.Append(delta);
                    return new SmartResponseUpdate(SmartResponseUpdateKind.Text, delta, answer.ToString(), null);
                case "Results":
                    var items = root.TryGetProperty("Results", out var r) && r.ValueKind == JsonValueKind.Array
                        ? JsonSerializer.Deserialize<List<SmartResponseItem>>(r.GetRawText(), Transport.Json) ?? new List<SmartResponseItem>()
                        : new List<SmartResponseItem>();
                    return new SmartResponseUpdate(SmartResponseUpdateKind.Results, "", answer.ToString(), items);
                case "done":
                    return new SmartResponseUpdate(SmartResponseUpdateKind.Done, "", answer.ToString(), null);
                case "error":
                    throw new HawkSearchException("Smart Response failed: " + (root.TryGetProperty("error", out var e) ? e.ToString() : json));
                default:
                    return null; // "session" and anything new
            }
        }

        private SmartResponseOptions Settings()
        {
            var s = transport.Options.SmartResponse;
            if (s == null || string.IsNullOrWhiteSpace(s.AccountId) || string.IsNullOrWhiteSpace(s.AgentId))
                throw new InvalidOperationException("Smart Response needs HawkSearchOptions.SmartResponse.AccountId and AgentId.");
            return s;
        }

        private Uri Endpoint() => new Uri(Settings().ApiUrl, "invocations");

        private Dictionary<string, object> Body(string query, bool stream, SearchRequest? searchRequest)
        {
            if (string.IsNullOrWhiteSpace(query)) throw new ArgumentException("Smart Response needs a query.", nameof(query));
            var s = Settings();
            var body = new Dictionary<string, object>
            {
                ["accountId"] = s.AccountId.Trim(),
                ["agentId"] = s.AgentId.Trim(),
                ["action"] = "smartResponse",
                ["stream"] = stream,
                ["query"] = query.Trim(),
            };
            if (s.SearchEndpoint != null) body["searchEndpoint"] = s.SearchEndpoint.ToString().TrimEnd('/');
            if (searchRequest != null)
            {
                // The search the visitor sees, as the Search API takes it (an object, not a string). The answer is
                // about the best matches, so the page and sort are left out.
                var search = Internal.Body.WithClient(searchRequest, transport.Options.ClientGuid, null);
                foreach (var key in new[] { "PageNo", "SortBy", "MaxPerPage", "ClientData" }) search.Remove(key);
                if (search["Keyword"] == null) search["Keyword"] = query.Trim();
                body["searchRequestJson"] = search;
            }
            return body;
        }
    }

    /// <summary>Settings for Smart Response (<see cref="HawkSearchOptions.SmartResponse"/>).</summary>
    public class SmartResponseOptions
    {
        /// <summary>Your engine's client group ID (in the Workbench: profile icon › Engine Info), e.g. "e3662".</summary>
        public string AccountId { get; set; } = "";

        /// <summary>The Smart Response agent (set up in e360; ask your HawkSearch contact).</summary>
        public string AgentId { get; set; } = "";

        /// <summary>The assistant service (default https://assistant-prod.hawksearch.net/).</summary>
        public Uri ApiUrl { get; set; } = new Uri("https://assistant-prod.hawksearch.net/");

        /// <summary>
        /// The search API the service searches. Leave it null for production engines; https://searchapi-test.hawksearch.net
        /// for an engine on test.
        /// </summary>
        public Uri? SearchEndpoint { get; set; }
    }

    /// <summary>The whole answer (<see cref="O:HawkSearch.Sdk.SmartResponse.SmartResponseClient.AskAsync"/>).</summary>
    public class SmartResponseAnswer
    {
        /// <summary>The answer, as text. Empty when the search finds nothing. Some agents mark words as **bold**.</summary>
        [JsonPropertyName("recommendation")] public string Recommendation { get; set; } = "";

        /// <summary>Why the agent answered as it did. Not meant for visitors.</summary>
        [JsonPropertyName("reasoning")] public string? Reasoning { get; set; }

        /// <summary>The items the answer is about.</summary>
        [JsonPropertyName("Results")] public List<SmartResponseItem> Results { get; set; } = new List<SmartResponseItem>();

        /// <summary>The model that wrote the answer.</summary>
        [JsonPropertyName("modelId")] public string? ModelId { get; set; }
    }

    /// <summary>An item the answer is about.</summary>
    public class SmartResponseItem
    {
        /// <summary>The item's unique ID in the index.</summary>
        [JsonPropertyName("DocId")] public string DocId { get; set; } = "";

        /// <summary>Why the agent picked it.</summary>
        [JsonPropertyName("reason")] public string? Reason { get; set; }

        /// <summary>The item's fields. Every field is a list of values: use <see cref="GetField"/> for the first one.</summary>
        [JsonPropertyName("Document")] public Dictionary<string, JsonElement> Document { get; set; } = new Dictionary<string, JsonElement>();

        /// <summary>The first value of a field ("name", "url"…), or null when the item has none.</summary>
        public string? GetField(string name)
        {
            if (!Document.TryGetValue(name, out var v)) return null;
            if (v.ValueKind == JsonValueKind.Array) v = v.EnumerateArray().FirstOrDefault();
            var s = v.ValueKind switch
            {
                JsonValueKind.String => v.GetString(),
                JsonValueKind.Undefined or JsonValueKind.Null => null,
                _ => v.GetRawText(),
            };
            return string.IsNullOrEmpty(s) ? null : s;
        }
    }

    /// <summary>What a streamed update carries.</summary>
    public enum SmartResponseUpdateKind
    {
        /// <summary>A few more words of the answer (<see cref="SmartResponseUpdate.Delta"/>).</summary>
        Text,
        /// <summary>The items the answer is about (<see cref="SmartResponseUpdate.Results"/>).</summary>
        Results,
        /// <summary>The answer is complete.</summary>
        Done,
    }

    /// <summary>One step of a streamed answer (<see cref="O:HawkSearch.Sdk.SmartResponse.SmartResponseClient.StreamAsync"/>).</summary>
    public class SmartResponseUpdate
    {
        internal SmartResponseUpdate(SmartResponseUpdateKind kind, string delta, string answer, List<SmartResponseItem>? results)
        {
            Kind = kind;
            Delta = delta;
            Answer = answer;
            Results = results ?? new List<SmartResponseItem>();
        }

        /// <summary>What this update carries.</summary>
        public SmartResponseUpdateKind Kind { get; }

        /// <summary>The words added by this update (Text updates).</summary>
        public string Delta { get; }

        /// <summary>The answer so far.</summary>
        public string Answer { get; }

        /// <summary>The items the answer is about (Results update; empty otherwise).</summary>
        public List<SmartResponseItem> Results { get; }
    }
}
