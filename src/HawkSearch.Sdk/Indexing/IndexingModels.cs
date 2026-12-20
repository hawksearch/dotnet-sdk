using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HawkSearch.Sdk.Indexing
{
    /// <summary>
    /// A document to index: field name → values. Field names must exist in the engine's Fields list (Workbench or
    /// <see cref="Fields.FieldsClient"/>); unknown fields are ignored by HawkSearch and reported back.
    /// </summary>
    public class IndexDocument : Dictionary<string, object>
    {
        /// <summary>The key HawkSearch uses for variants (child documents) on engines with variant logic.</summary>
        public const string VariantsKey = "hawk_child_attributes";

        /// <summary>Creates an empty document.</summary>
        public IndexDocument() : base(StringComparer.Ordinal) { }

        /// <summary>Sets a field's values (null and empty values are dropped). Returns the document, for chaining.</summary>
        public IndexDocument Set(string field, params string?[] values)
        {
            if (string.IsNullOrWhiteSpace(field)) throw new ArgumentException("A field name is required.", nameof(field));
            this[field] = (values ?? Array.Empty<string?>()).Where(v => !string.IsNullOrEmpty(v)).Select(v => v!).ToList();
            return this;
        }

        /// <summary>Sets a field from several values.</summary>
        public IndexDocument Set(string field, IEnumerable<string?> values) => Set(field, values?.ToArray() ?? Array.Empty<string?>());

        /// <summary>Sets the variants (child documents). Only for engines with variant logic switched on.</summary>
        public IndexDocument SetVariants(IEnumerable<IndexDocument> variants)
        {
            this[VariantsKey] = variants.ToList();
            return this;
        }
    }

    /// <summary>What happened to a batch of documents sent with index-items or update-items.</summary>
    public class IndexingResult
    {
        /// <summary>Documents stored.</summary>
        public int Succeeded { get; set; }
        /// <summary>Documents stored with warnings (usually ignored fields).</summary>
        public int Warnings { get; set; }
        /// <summary>Documents HawkSearch rejected.</summary>
        public int Failed { get; set; }
        /// <summary>Fields HawkSearch ignored because they aren't in the engine's Fields list.</summary>
        public SortedSet<string> IgnoredFields { get; } = new SortedSet<string>(StringComparer.Ordinal);
        /// <summary>HawkSearch's messages for rejected documents (up to 50).</summary>
        public List<string> Errors { get; } = new List<string>();
        /// <summary>Number of requests sent.</summary>
        public int Batches { get; set; }

        /// <summary>Stored documents, warnings included.</summary>
        public int Stored => Succeeded + Warnings;

        /// <summary>Throws when any document was rejected (safe indexing: don't switch to an index that lost items).</summary>
        public IndexingResult ThrowIfFailed()
        {
            if (Failed > 0) throw new HawkSearchException($"HawkSearch rejected {Failed} document(s). First: {Errors.FirstOrDefault() ?? "(no message)"}");
            return this;
        }

        internal void Add(IndexingResult other)
        {
            Succeeded += other.Succeeded;
            Warnings += other.Warnings;
            Failed += other.Failed;
            Batches += other.Batches;
            foreach (var f in other.IgnoredFields) IgnoredFields.Add(f);
            foreach (var e in other.Errors) if (Errors.Count < 50) Errors.Add(e);
        }
    }

    /// <summary>A hierarchy (category tree) entry.</summary>
    public class Hierarchy
    {
        /// <summary>This entry's id (the value documents carry in the hierarchical field).</summary>
        public string HierarchyId { get; set; } = "";
        /// <summary>Name to show.</summary>
        public string Name { get; set; } = "";
        /// <summary>The parent's id ("0" or empty for a top-level entry).</summary>
        public string ParentHierarchyId { get; set; } = "0";
        /// <summary>Active.</summary>
        public bool IsActive { get; set; } = true;
        /// <summary>Sort order among siblings.</summary>
        public int SortOrder { get; set; }
        /// <summary>Custom data.</summary>
        public string? Custom { get; set; }
        /// <summary>Everything else HawkSearch sent.</summary>
        [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }
    }

    internal class IndexNameBody
    {
        public string IndexName { get; set; } = "";
    }

    internal class IndexItemsResponse
    {
        public Summary? Summary { get; set; }
        public List<ItemStatus>? Items { get; set; }
    }

    internal class Summary
    {
        public int Succeeded { get; set; }
        public int Warnings { get; set; }
        public int Failed { get; set; }
    }

    internal class ItemStatus
    {
        public string? Status { get; set; }
        public string? IgnoredFields { get; set; }
        [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }
    }

    internal class UpdateItemsResponse
    {
        public bool? IsSuccess { get; set; }
        public List<UpdateStatus>? IndexingResponses { get; set; }
    }

    internal class UpdateStatus
    {
        public string? Status { get; set; }
        public string? Message { get; set; }
    }

    internal class IndexNamesResponse
    {
        public List<string>? IndexNames { get; set; }
    }

    internal class HierarchiesResponse
    {
        public List<Hierarchy>? Hierarchies { get; set; }
    }
}
