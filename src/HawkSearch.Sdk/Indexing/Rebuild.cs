using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using HawkSearch.Sdk.Search;

namespace HawkSearch.Sdk.Indexing
{
    /// <summary>Settings for <see cref="IndexingClient.RebuildAsync"/>.</summary>
    public class RebuildOptions
    {
        /// <summary>Hierarchy entries (category tree) for the new index. Sent and rebuilt before the items.</summary>
        public IEnumerable<Hierarchy>? Hierarchies { get; set; }

        /// <summary>
        /// Switch search to the new index when it passes the checks (default true). False builds and checks the
        /// new index but leaves it non-current: a test run.
        /// </summary>
        public bool SetCurrent { get; set; } = true;

        /// <summary>
        /// Refuse to switch when fewer items than this were stored (default 1). Set it close to your catalogue's
        /// size so a broken export (an empty or half-read source) never replaces a good index.
        /// </summary>
        public int MinimumItems { get; set; } = 1;

        /// <summary>
        /// Fail when HawkSearch dropped fields that aren't on the engine (default false: they are listed in
        /// <see cref="IndexingResult.IgnoredFields"/>). Turn it on once your fields are set up.
        /// </summary>
        public bool FailOnIgnoredFields { get; set; }

        /// <summary>
        /// After switching, search until HawkSearch answers with results; if it doesn't within
        /// <see cref="SearchCheckTimeout"/>, switch back to the previous index and fail (default true).
        /// </summary>
        public bool CheckSearch { get; set; } = true;

        /// <summary>
        /// Also require the search to count exactly as many items as were stored (default false). Leave it off when
        /// visibility rules, tabs or variants make the search count differ from the number of items sent.
        /// </summary>
        public bool RequireExactSearchCount { get; set; }

        /// <summary>How long to wait for search to answer from the new index (default 3 minutes: a brand-new engine takes a while).</summary>
        public TimeSpan SearchCheckTimeout { get; set; } = TimeSpan.FromMinutes(3);

        /// <summary>Time between search checks (default 10 seconds).</summary>
        public TimeSpan SearchCheckInterval { get; set; } = TimeSpan.FromSeconds(10);

        /// <summary>Delete the new index when the run fails before switching (default true; HawkSearch allows only 2 indexes per engine).</summary>
        public bool DeleteFailedIndex { get; set; } = true;
    }

    /// <summary>The steps of <see cref="IndexingClient.RebuildAsync"/>, in order.</summary>
    public enum RebuildStep
    {
        /// <summary>Deleting leftover non-current indexes (an engine holds 2).</summary>
        CleaningUp,
        /// <summary>Creating the new index.</summary>
        CreatingIndex,
        /// <summary>Sending and rebuilding the hierarchy.</summary>
        Hierarchies,
        /// <summary>Sending the items.</summary>
        Items,
        /// <summary>Checking what HawkSearch stored.</summary>
        Verifying,
        /// <summary>Rebuilding the new index and making it current.</summary>
        Switching,
        /// <summary>Searching the new current index.</summary>
        CheckingSearch,
        /// <summary>Finished.</summary>
        Done,
    }

    /// <summary>Progress of a rebuild.</summary>
    public class RebuildProgress
    {
        /// <summary>The step running.</summary>
        public RebuildStep Step { get; set; }
        /// <summary>What happened, in a sentence (for a log).</summary>
        public string Message { get; set; } = "";
        /// <summary>Items stored so far (during <see cref="RebuildStep.Items"/>).</summary>
        public int Stored { get; set; }
    }

    /// <summary>What a rebuild did.</summary>
    public class RebuildResult
    {
        /// <summary>The new index.</summary>
        public string IndexName { get; set; } = "";
        /// <summary>The index that was current before (kept as a fallback until the next rebuild), or null.</summary>
        public string? PreviousIndex { get; set; }
        /// <summary>True when search now uses the new index.</summary>
        public bool Switched { get; set; }
        /// <summary>Items sent.</summary>
        public int Sent { get; set; }
        /// <summary>What HawkSearch stored, rejected and ignored.</summary>
        public IndexingResult Indexing { get; set; } = new IndexingResult();
        /// <summary>Hierarchy entries sent.</summary>
        public int Hierarchies { get; set; }
        /// <summary>The search count after the switch (null when not checked).</summary>
        public int? SearchCount { get; set; }
        /// <summary>Leftover indexes deleted before the run.</summary>
        public List<string> DeletedIndexes { get; } = new List<string>();
    }

    /// <summary>A rebuild stopped. Search still uses the index it used before (<see cref="RebuildResult.PreviousIndex"/>).</summary>
    public class RebuildException : HawkSearchException
    {
        /// <summary>What the rebuild had done when it stopped.</summary>
        public RebuildResult Result { get; }

        /// <summary>The step that failed.</summary>
        public RebuildStep Step { get; }

        /// <summary>Creates the exception.</summary>
        public RebuildException(string message, RebuildStep step, RebuildResult result, Exception? inner = null)
            : base(message, (inner as HawkSearchException)?.StatusCode, (inner as HawkSearchException)?.ResponseBody, (inner as HawkSearchException)?.RequestUri, inner)
        {
            Step = step;
            Result = result;
        }
    }

    public partial class IndexingClient
    {
        /// <summary>
        /// A safe full reindex in one call: deletes leftover non-current indexes, creates a new index, sends the
        /// hierarchy and the items, checks that HawkSearch stored every item, rebuilds the new index, switches search
        /// to it, and searches it. Search keeps using the old index until every check has passed; if search doesn't
        /// answer from the new index, it is switched back. The previous index is kept as a fallback until the next
        /// rebuild. Throws <see cref="RebuildException"/> when a step fails.
        /// <para>Create the engine's fields first (<c>Fields.CreateMissingFieldsAsync</c>): HawkSearch drops unknown fields.</para>
        /// </summary>
        /// <param name="documents">Every item. Any enumerable: it is read once, in batches, so it can stream from a database.</param>
        /// <param name="options">Settings (hierarchies, checks); null for the defaults.</param>
        /// <param name="progress">Optional progress reports, one per step and per batch.</param>
        /// <param name="cancellationToken">Cancels the run. A run cancelled before the switch leaves search on the old index.</param>
        public async Task<RebuildResult> RebuildAsync(IEnumerable<IndexDocument> documents, RebuildOptions? options = null, IProgress<RebuildProgress>? progress = null, CancellationToken cancellationToken = default)
        {
            if (documents == null) throw new ArgumentNullException(nameof(documents));
            options ??= new RebuildOptions();
            if (search == null) throw new InvalidOperationException("RebuildAsync needs a client created by HawkSearchClient.");
            var result = new RebuildResult();
            var step = RebuildStep.CleaningUp;
            void Say(string message, int stored = 0) => progress?.Report(new RebuildProgress { Step = step, Message = message, Stored = stored });

            try
            {
                // 1. An engine holds 2 indexes: remove leftovers (a failed run, the last fallback). Never the current one.
                result.PreviousIndex = await GetCurrentIndexAsync(cancellationToken).ConfigureAwait(false);
                foreach (var name in await GetIndexesAsync(cancellationToken).ConfigureAwait(false))
                {
                    if (string.Equals(name, result.PreviousIndex, StringComparison.OrdinalIgnoreCase)) continue;
                    await transport.PostAsync<string>("index", "api/v2/indexing/delete-index", Named(name), null, apiKey: true, cancellationToken).ConfigureAwait(false);
                    result.DeletedIndexes.Add(name);
                    Say($"Deleted leftover index {name}");
                }

                step = RebuildStep.CreatingIndex;
                result.IndexName = await CreateIndexAsync(cancellationToken).ConfigureAwait(false);
                Say($"Created {result.IndexName}");

                // 2. Hierarchy before items (HawkSearch requirement).
                var hierarchies = options.Hierarchies?.ToList();
                if (hierarchies is { Count: > 0 })
                {
                    step = RebuildStep.Hierarchies;
                    await UpsertHierarchiesAsync(result.IndexName, hierarchies, cancellationToken).ConfigureAwait(false);
                    await RebuildHierarchiesAsync(result.IndexName, cancellationToken).ConfigureAwait(false);
                    result.Hierarchies = hierarchies.Count;
                    Say($"Sent {hierarchies.Count} hierarchy entries");
                }

                // 3. Items.
                step = RebuildStep.Items;
                var counted = Counting(documents, n => result.Sent = n);
                var itemProgress = progress == null ? null : new InlineProgress<IndexingResult>(r => Say($"{r.Stored} items stored", r.Stored));
                result.Indexing = await IndexItemsAsync(result.IndexName, counted, itemProgress, cancellationToken).ConfigureAwait(false);

                // 4. Checks on what HawkSearch confirmed (a new index can't be searched until it is current).
                step = RebuildStep.Verifying;
                var stored = result.Indexing.Stored;
                if (result.Indexing.Failed > 0)
                    throw new InvalidOperationException($"HawkSearch rejected {result.Indexing.Failed} of {result.Sent} items. First error: {result.Indexing.Errors.FirstOrDefault() ?? "(none given)"}");
                if (stored != result.Sent)
                    throw new InvalidOperationException($"HawkSearch stored {stored} of {result.Sent} items.");
                if (stored < options.MinimumItems)
                    throw new InvalidOperationException($"Only {stored} items stored; at least {options.MinimumItems} are required (RebuildOptions.MinimumItems).");
                if (options.FailOnIgnoredFields && result.Indexing.IgnoredFields.Count > 0)
                    throw new InvalidOperationException($"HawkSearch ignored fields the engine doesn't have: {string.Join(", ", result.Indexing.IgnoredFields)}.");
                Say($"{stored} of {result.Sent} items stored" + (result.Indexing.IgnoredFields.Count > 0 ? $"; fields ignored: {string.Join(", ", result.Indexing.IgnoredFields)}" : ""));

                if (!options.SetCurrent)
                {
                    step = RebuildStep.Done;
                    Say($"Left {result.IndexName} non-current (SetCurrent = false)");
                    return result;
                }
            }
            catch (Exception e) when (!(e is RebuildException))
            {
                var deleted = false;
                if (options.DeleteFailedIndex && !string.IsNullOrEmpty(result.IndexName))
                {
                    try
                    {
                        await transport.PostAsync<string>("index", "api/v2/indexing/delete-index", Named(result.IndexName), null, apiKey: true, CancellationToken.None).ConfigureAwait(false);
                        deleted = true;
                    }
                    catch (Exception) { /* keep the first error */ }
                }
                if (e is OperationCanceledException && cancellationToken.IsCancellationRequested) throw;
                var what = $"failed: {e.Message}";
                throw new RebuildException($"Rebuild {what} (step {step}). Search still uses {result.PreviousIndex ?? "no index"}." + (deleted ? $" The new index {result.IndexName} was deleted." : ""), step, result, e);
            }

            // 5. Rebuild, then switch.
            step = RebuildStep.Switching;
            try
            {
                await RebuildAllAsync(result.IndexName, cancellationToken).ConfigureAwait(false);
                await SetCurrentIndexAsync(result.IndexName, cancellationToken).ConfigureAwait(false);
                result.Switched = true;
                Say($"Search now uses {result.IndexName} (was {result.PreviousIndex ?? "none"})");
            }
            catch (Exception e)
            {
                throw new RebuildException($"Rebuild failed while switching to {result.IndexName}: {e.Message}. Search still uses {result.PreviousIndex ?? "no index"}; the new index was kept for inspection.", step, result, e);
            }

            // 6. Search the new index; switch back if it doesn't answer.
            if (options.CheckSearch)
            {
                step = RebuildStep.CheckingSearch;
                var problem = await CheckSearchAsync(result, options, cancellationToken).ConfigureAwait(false);
                if (problem != null)
                {
                    var back = "no previous index to switch back to";
                    if (result.PreviousIndex != null)
                    {
                        await SetCurrentIndexAsync(result.PreviousIndex, CancellationToken.None).ConfigureAwait(false);
                        result.Switched = false;
                        back = $"switched back to {result.PreviousIndex}";
                    }
                    throw new RebuildException($"Search check failed on {result.IndexName}: {problem}; {back}.", step, result);
                }
                Say($"Search finds {result.SearchCount} items");
            }

            step = RebuildStep.Done;
            Say("Done");
            return result;
        }

        private async Task<string?> CheckSearchAsync(RebuildResult result, RebuildOptions options, CancellationToken ct)
        {
            var deadline = DateTime.UtcNow + options.SearchCheckTimeout;
            string problem;
            while (true)
            {
                try
                {
                    var r = await search!.SearchAsync(new SearchRequest { Keyword = "" }, null, ct).ConfigureAwait(false);
                    result.SearchCount = r.Pagination.NofResults;
                    if (r.Pagination.NofResults == 0) problem = "search finds no items";
                    else if (options.RequireExactSearchCount && r.Pagination.NofResults != result.Indexing.Stored)
                        problem = $"search finds {r.Pagination.NofResults} items, {result.Indexing.Stored} were stored";
                    else return null;
                }
                catch (HawkSearchException e)
                {
                    problem = e.Message; // a brand-new engine answers 400 for a while after its first index goes live
                }
                if (DateTime.UtcNow + options.SearchCheckInterval > deadline) return problem;
                await Task.Delay(options.SearchCheckInterval, ct).ConfigureAwait(false);
            }
        }

        private static IEnumerable<IndexDocument> Counting(IEnumerable<IndexDocument> source, Action<int> count)
        {
            var n = 0;
            foreach (var d in source)
            {
                n++;
                count(n);
                yield return d;
            }
        }

        /// <summary>Reports synchronously (Progress&lt;T&gt; posts to the captured context and can arrive late).</summary>
        private sealed class InlineProgress<T> : IProgress<T>
        {
            private readonly Action<T> report;
            public InlineProgress(Action<T> report) => this.report = report;
            public void Report(T value) => report(value);
        }
    }
}
