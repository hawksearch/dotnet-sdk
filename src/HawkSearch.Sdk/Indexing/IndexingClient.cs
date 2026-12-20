using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using HawkSearch.Sdk.Internal;
using HawkSearch.Sdk.Search;

namespace HawkSearch.Sdk.Indexing
{
    /// <summary>
    /// The indexing API (index host). Needs the API key: run it on a server or in a job, never in a browser.
    /// <para>
    /// Safe full reindex in one call: <see cref="RebuildAsync"/>. By hand: delete leftover non-current indexes
    /// (an engine holds 2) → <see cref="CreateIndexAsync"/> → <see cref="UpsertHierarchiesAsync"/> and
    /// <see cref="RebuildHierarchiesAsync"/> (if any) → <see cref="IndexItemsAsync"/> (check the result: a new index
    /// can't be searched until it is current) → <see cref="RebuildAllAsync"/> → <see cref="SetCurrentIndexAsync"/> →
    /// search. Search keeps using the current index until you switch.
    /// </para>
    /// </summary>
    public partial class IndexingClient
    {
        private static readonly TimeSpan LongCall = TimeSpan.FromMinutes(10);
        private readonly Transport transport;
        private readonly SearchClient? search;

        internal IndexingClient(Transport transport, SearchClient? search = null)
        {
            this.transport = transport;
            this.search = search;
        }

        /// <summary>All indexes of the engine (an empty list for a brand-new engine).</summary>
        public async Task<IReadOnlyList<string>> GetIndexesAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                var r = await transport.GetAsync<IndexNamesResponse>("index", "api/v2/indexing/", apiKey: true, cancellationToken).ConfigureAwait(false);
                return r?.IndexNames ?? new List<string>();
            }
            catch (HawkSearchException e) when (e.StatusCode == HttpStatusCode.BadRequest && (e.ResponseBody ?? "").IndexOf("no ind", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return new List<string>(); // a new engine answers 400 "There are no indices."
            }
        }

        /// <summary>The index search uses now (null when none is current).</summary>
        public async Task<string?> GetCurrentIndexAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                var r = await transport.GetAsync<IndexNameBody>("index", "api/v2/indexing/current", apiKey: true, cancellationToken).ConfigureAwait(false);
                return string.IsNullOrEmpty(r?.IndexName) ? null : r!.IndexName;
            }
            catch (HawkSearchException e) when (e.StatusCode == HttpStatusCode.BadRequest || e.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }
        }

        /// <summary>Creates a new, empty index with the engine's fields and returns its name. It is not current until you switch to it.</summary>
        public async Task<string> CreateIndexAsync(CancellationToken cancellationToken = default)
        {
            var r = await transport.PostAsync<IndexNameBody>("index", "api/v2/indexing/create", new { }, null, apiKey: true, cancellationToken).ConfigureAwait(false);
            if (string.IsNullOrEmpty(r?.IndexName)) throw new HawkSearchException("HawkSearch did not return the new index's name.");
            return r!.IndexName;
        }

        /// <summary>Makes an index the one search uses.</summary>
        public Task SetCurrentIndexAsync(string indexName, CancellationToken cancellationToken = default)
            => transport.PostAsync<string>("index", "api/v2/indexing/set-current", Named(indexName), null, apiKey: true, cancellationToken);

        /// <summary>Deletes an index. Refuses to delete the current one.</summary>
        public async Task DeleteIndexAsync(string indexName, CancellationToken cancellationToken = default)
        {
            var current = await GetCurrentIndexAsync(cancellationToken).ConfigureAwait(false);
            if (string.Equals(current, indexName, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"{indexName} is the current index: switch to another index before deleting it.");
            await transport.PostAsync<string>("index", "api/v2/indexing/delete-index", Named(indexName), null, apiKey: true, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// Adds or replaces documents (a document with an existing id is replaced entirely). Sent in batches of
        /// <see cref="HawkSearchOptions.IndexingBatchSize"/> documents and at most
        /// <see cref="HawkSearchOptions.IndexingBatchBytes"/>. Rejected documents are counted, not thrown: call
        /// <see cref="IndexingResult.ThrowIfFailed"/> to stop on any rejection.
        /// </summary>
        public async Task<IndexingResult> IndexItemsAsync(string indexName, IEnumerable<IndexDocument> documents, IProgress<IndexingResult>? progress = null, CancellationToken cancellationToken = default)
        {
            var total = new IndexingResult();
            foreach (var batch in Batches(documents))
            {
                var r = await transport.PostAsync<IndexItemsResponse>("index", "api/v2/indexing/index-items", new { IndexName = indexName, Items = batch }, null, apiKey: true, cancellationToken, LongCall).ConfigureAwait(false);
                var part = new IndexingResult { Batches = 1, Succeeded = r?.Summary?.Succeeded ?? 0, Warnings = r?.Summary?.Warnings ?? 0, Failed = r?.Summary?.Failed ?? 0 };
                foreach (var item in r?.Items ?? new List<ItemStatus>())
                {
                    if (!string.IsNullOrEmpty(item.IgnoredFields)) foreach (var f in IgnoredFieldNames(item.IgnoredFields!)) part.IgnoredFields.Add(f);
                    if (string.Equals(item.Status, "Failed", StringComparison.OrdinalIgnoreCase) && part.Errors.Count < 50)
                        part.Errors.Add(JsonSerializer.Serialize(item.Extra ?? new Dictionary<string, JsonElement>()));
                }
                total.Add(part);
                progress?.Report(total);
            }
            return total;
        }

        /// <summary>
        /// Partial update: only the fields sent change (a document with a new id is added). For real-time updates
        /// to the live index.
        /// </summary>
        public async Task<IndexingResult> UpdateItemsAsync(string indexName, IEnumerable<IndexDocument> documents, CancellationToken cancellationToken = default)
        {
            var total = new IndexingResult();
            foreach (var batch in Batches(documents))
            {
                var r = await transport.PostAsync<UpdateItemsResponse>("index", "api/v2/indexing/update-items", new { IndexName = indexName, Items = batch }, null, apiKey: true, cancellationToken, LongCall).ConfigureAwait(false);
                var rows = r?.IndexingResponses ?? new List<UpdateStatus>();
                var part = new IndexingResult { Batches = 1 };
                part.Succeeded = rows.Count(x => x.Status == "Success");
                var failed = rows.Where(x => x.Status != "Success" && x.Status != "Summary").ToList();
                part.Failed = failed.Count;
                if (r?.IsSuccess == false && failed.Count == 0) { part.Failed = batch.Count; part.Errors.Add("IsSuccess is false"); }
                foreach (var f in failed.Take(50)) part.Errors.Add(f.Message ?? f.Status ?? "Failed");
                total.Add(part);
            }
            return total;
        }

        /// <summary>Removes documents by id (ids not in the index are ignored by HawkSearch).</summary>
        public async Task DeleteItemsAsync(string indexName, IEnumerable<string> ids, CancellationToken cancellationToken = default)
        {
            var list = ids.Where(i => !string.IsNullOrWhiteSpace(i)).Distinct().ToList();
            for (var i = 0; i < list.Count; i += transport.Options.IndexingBatchSize)
            {
                var chunk = list.Skip(i).Take(transport.Options.IndexingBatchSize).ToList();
                await transport.PostAsync<string>("index", "api/v2/indexing/delete-items", new { IndexName = indexName, Ids = chunk }, null, apiKey: true, cancellationToken).ConfigureAwait(false);
            }
        }

        /// <summary>Rebuilds an index after indexing (facet counts, autocomplete). Can take minutes on large indexes.</summary>
        public Task RebuildAllAsync(string indexName, CancellationToken cancellationToken = default)
            => transport.PostAsync<string>("index", "api/v2/indexing/rebuild-all", Named(indexName), null, apiKey: true, cancellationToken, LongCall);

        /// <summary>Adds or updates hierarchy entries (category trees), in batches of at most 125 (HawkSearch refuses more).</summary>
        public async Task UpsertHierarchiesAsync(string indexName, IEnumerable<Hierarchy> hierarchies, CancellationToken cancellationToken = default)
        {
            var list = hierarchies.ToList();
            var size = Math.Min(125, transport.Options.IndexingBatchSize);
            for (var i = 0; i < list.Count; i += size)
            {
                var chunk = list.Skip(i).Take(size).ToList();
                await transport.PostAsync<string>("index", "api/hierarchy/upsert", new { IndexName = indexName, Hierarchies = chunk }, null, apiKey: true, cancellationToken).ConfigureAwait(false);
            }
        }

        /// <summary>The hierarchy entries of an index.</summary>
        public async Task<IReadOnlyList<Hierarchy>> GetHierarchiesAsync(string indexName, CancellationToken cancellationToken = default)
        {
            var text = await transport.PostAsync<string>("index", "api/hierarchy", Named(indexName), null, apiKey: true, cancellationToken).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(text)) return new List<Hierarchy>();
            var trimmed = text.TrimStart();
            return trimmed.StartsWith("[")
                ? JsonSerializer.Deserialize<List<Hierarchy>>(text, Transport.Json) ?? new List<Hierarchy>()
                : JsonSerializer.Deserialize<HierarchiesResponse>(text, Transport.Json)?.Hierarchies ?? new List<Hierarchy>();
        }

        /// <summary>Removes hierarchy entries by id.</summary>
        public async Task DeleteHierarchiesAsync(string indexName, IEnumerable<string> ids, CancellationToken cancellationToken = default)
        {
            Named(indexName);
            var list = ids.Where(i => !string.IsNullOrWhiteSpace(i)).Distinct().ToList();
            for (var i = 0; i < list.Count; i += 125)
            {
                var chunk = list.Skip(i).Take(125).ToList();
                await transport.PostAsync<string>("index", "api/hierarchy/delete-items", new { IndexName = indexName, Ids = chunk }, null, apiKey: true, cancellationToken).ConfigureAwait(false);
            }
        }

        /// <summary>Removes every hierarchy entry of an index.</summary>
        public Task DeleteAllHierarchiesAsync(string indexName, CancellationToken cancellationToken = default)
            => transport.PostAsync<string>("index", "api/hierarchy/delete-all", Named(indexName), null, apiKey: true, cancellationToken);

        /// <summary>Rebuilds the hierarchy after upserting entries.</summary>
        public Task RebuildHierarchiesAsync(string indexName, CancellationToken cancellationToken = default)
            => transport.PostAsync<string>("index", "api/hierarchy/rebuild", Named(indexName), null, apiKey: true, cancellationToken, LongCall);

        private static IndexNameBody Named(string indexName)
        {
            if (string.IsNullOrWhiteSpace(indexName)) throw new ArgumentException("An index name is required.", nameof(indexName));
            return new IndexNameBody { IndexName = indexName };
        }

        /// <summary>Splits documents into batches by count and by serialised size.</summary>
        internal IEnumerable<List<IndexDocument>> Batches(IEnumerable<IndexDocument> documents)
        {
            var maxCount = transport.Options.IndexingBatchSize;
            var maxBytes = transport.Options.IndexingBatchBytes - 256; // room for the envelope
            var batch = new List<IndexDocument>();
            var bytes = 0;
            foreach (var doc in documents)
            {
                if (doc == null) continue;
                var size = Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(doc, Transport.Json)) + 1;
                if (size > maxBytes) throw new HawkSearchException($"A document is {size:N0} bytes, larger than the {maxBytes:N0}-byte batch limit (id: {IdOf(doc)}).");
                if (batch.Count > 0 && (batch.Count >= maxCount || bytes + size > maxBytes))
                {
                    yield return batch;
                    batch = new List<IndexDocument>();
                    bytes = 0;
                }
                batch.Add(doc);
                bytes += size;
            }
            if (batch.Count > 0) yield return batch;
        }

        private static string IdOf(IndexDocument doc)
            => doc.TryGetValue("id", out var v) && v is IEnumerable<string> s ? s.FirstOrDefault() ?? "?" : "?";

        private static IEnumerable<string> IgnoredFieldNames(string json)
        {
            try
            {
                using var d = JsonDocument.Parse(json);
                if (d.RootElement.ValueKind == JsonValueKind.Object) return d.RootElement.EnumerateObject().Select(p => p.Name).ToList();
                if (d.RootElement.ValueKind == JsonValueKind.Array) return d.RootElement.EnumerateArray().Select(e => e.ToString()).ToList();
            }
            catch (JsonException) { }
            return new[] { json };
        }
    }
}
