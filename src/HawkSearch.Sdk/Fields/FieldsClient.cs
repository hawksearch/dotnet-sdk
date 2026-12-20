using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using HawkSearch.Sdk.Internal;

namespace HawkSearch.Sdk.Fields
{
    /// <summary>
    /// The engine's fields (dashboard API v11). Needs the API key. Read and create only: changing or deleting a
    /// field can break search, so do that in the Workbench.
    /// </summary>
    public class FieldsClient
    {
        private readonly Transport transport;

        internal FieldsClient(Transport transport) => this.transport = transport;

        /// <summary>Every field of the engine.</summary>
        public async Task<IReadOnlyList<Field>> GetFieldsAsync(CancellationToken cancellationToken = default)
            => await transport.GetAsync<List<Field>>("dashboard", "api/v11/Field", apiKey: true, cancellationToken).ConfigureAwait(false) ?? new List<Field>();

        /// <summary>One field by name (null when it doesn't exist).</summary>
        public async Task<Field?> GetFieldAsync(string name, CancellationToken cancellationToken = default)
            => (await GetFieldsAsync(cancellationToken).ConfigureAwait(false)).FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// Creates a field. New fields are used by the next index you create (an existing index doesn't get them).
        /// Use <see cref="Field.Create"/> for sensible defaults.
        /// </summary>
        public Task<Field> CreateFieldAsync(Field field, CancellationToken cancellationToken = default)
        {
            if (field == null || string.IsNullOrWhiteSpace(field.Name)) throw new ArgumentException("The field needs a name.", nameof(field));
            return transport.PostAsync<Field>("dashboard", "api/v11/Field", field, null, apiKey: true, cancellationToken);
        }

        /// <summary>Creates the fields the engine doesn't have yet (matched by name) and returns the names created. Existing fields are left as they are.</summary>
        public async Task<IReadOnlyList<string>> CreateMissingFieldsAsync(IEnumerable<Field> fields, CancellationToken cancellationToken = default)
        {
            var existing = new HashSet<string>((await GetFieldsAsync(cancellationToken).ConfigureAwait(false)).Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
            var created = new List<string>();
            foreach (var f in fields)
            {
                if (existing.Contains(f.Name)) continue;
                await CreateFieldAsync(f, cancellationToken).ConfigureAwait(false);
                existing.Add(f.Name);
                created.Add(f.Name);
            }
            return created;
        }
    }

    /// <summary>A field definition (dashboard API). Properties not modelled here are kept in <see cref="Extra"/>.</summary>
    public class Field
    {
        /// <summary>Field id (set by HawkSearch).</summary>
        public int? FieldId { get; set; }
        /// <summary>Field name, as used in documents (lowercase recommended).</summary>
        public string Name { get; set; } = "";
        /// <summary>Label shown in the Workbench.</summary>
        public string? Label { get; set; }
        /// <summary>"keyword" (default) or "text".</summary>
        public string? FieldType { get; set; }
        /// <summary>Data type: String, Number, Date, Boolean.</summary>
        public string? Type { get; set; }
        /// <summary>The primary key (one per engine, usually "id").</summary>
        public bool IsPrimaryKey { get; set; }
        /// <summary>Returned with results.</summary>
        public bool IsOutput { get; set; } = true;
        /// <summary>Searchable.</summary>
        public bool IsQuery { get; set; }
        /// <summary>Search weight (must be 1 unless the field is searchable).</summary>
        public double Boost { get; set; } = 1;
        /// <summary>Can be sorted on.</summary>
        public bool IsSort { get; set; }
        /// <summary>Used for spelling suggestions.</summary>
        public bool IsDictionary { get; set; }
        /// <summary>Phrase matching.</summary>
        public bool IsShingle { get; set; }
        /// <summary>Exact keyword matching.</summary>
        public bool IsKeywordText { get; set; }
        /// <summary>Strip HTML before indexing.</summary>
        public bool StripHtml { get; set; }
        /// <summary>Holds hierarchy ids (category tree).</summary>
        public bool IsHierarchical { get; set; }
        /// <summary>Hidden in the Workbench.</summary>
        public bool IsHidden { get; set; }
        /// <summary>A variant (child) field. Only sent when true.</summary>
        public bool? IsChild { get; set; }
        /// <summary>Query iterations (searchable fields need at least one).</summary>
        public List<int>? Iterations { get; set; }
        /// <summary>Everything else HawkSearch sent.</summary>
        [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }

        /// <summary>
        /// A field with the defaults HawkSearch's connectors use: keyword field, returned with results; when
        /// <paramref name="searchable"/>, also queried (iteration 1), phrase-matched and used for spelling.
        /// Don't make every field searchable: it slows search and blurs relevance.
        /// </summary>
        public static Field Create(string name, string? label = null, bool searchable = false, string type = "String", bool sortable = false, bool primaryKey = false)
        {
            var text = type == "String";
            return new Field
            {
                Name = name,
                Label = label ?? name,
                FieldType = "keyword",
                Type = type,
                IsPrimaryKey = primaryKey,
                IsOutput = true,
                IsQuery = searchable,
                Boost = 1,
                IsShingle = searchable && text,
                IsDictionary = searchable,
                IsSort = sortable,
                IsKeywordText = type != "Boolean" && !primaryKey,
                Iterations = searchable ? new List<int> { 1 } : null,
            };
        }
    }
}
