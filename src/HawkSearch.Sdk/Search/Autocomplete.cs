using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace HawkSearch.Sdk.Search
{
    /// <summary>Autocomplete suggestions for what the visitor has typed so far (POST /api/v2/autocomplete).</summary>
    public class AutocompleteRequest
    {
        /// <summary>What the visitor has typed.</summary>
        public string Keyword { get; set; } = "";

        /// <summary>Also return each product and content suggestion's full document (default true).</summary>
        public bool? DisplayFullResponse { get; set; } = true;

        /// <summary>Limit suggestions to these facet selections.</summary>
        public Dictionary<string, List<string>>? FacetSelections { get; set; }

        /// <summary>Suggest within a landing page.</summary>
        public string? CustomUrl { get; set; }

        /// <summary>Use another index than the current one.</summary>
        public string? IndexName { get; set; }

        /// <summary>Only return these fields in each document.</summary>
        public List<string>? FieldOverride { get; set; }

        /// <summary>Visitor data (filled from the visitor you pass, unless set).</summary>
        public ClientData? ClientData { get; set; }
    }

    /// <summary>Autocomplete suggestions.</summary>
    public class AutocompleteResponse
    {
        /// <summary>Products matching what was typed.</summary>
        public int ProductCount { get; set; }
        /// <summary>Content matching what was typed.</summary>
        public int ContentCount { get; set; }
        /// <summary>Total matches.</summary>
        public int Count { get; set; }
        /// <summary>Product suggestions.</summary>
        public List<AutocompleteItem> Products { get; set; } = new List<AutocompleteItem>();
        /// <summary>Content suggestions.</summary>
        public List<AutocompleteItem> Content { get; set; } = new List<AutocompleteItem>();
        /// <summary>Category suggestions.</summary>
        public List<AutocompleteCategory> Categories { get; set; } = new List<AutocompleteCategory>();
        /// <summary>Popular searches.</summary>
        public List<AutocompletePopular> Popular { get; set; } = new List<AutocompletePopular>();
        /// <summary>Heading for products, as set in the Workbench.</summary>
        public string? ProductHeading { get; set; }
        /// <summary>Heading for content.</summary>
        public string? ContentHeading { get; set; }
        /// <summary>Heading for categories.</summary>
        public string? CategoryHeading { get; set; }
        /// <summary>Heading for popular searches.</summary>
        public string? PopularHeading { get; set; }
        /// <summary>Label of the "view all" button.</summary>
        public string? ViewAllButtonLabel { get; set; }
        /// <summary>
        /// True when this is an Instant Engage answer (the keyword was empty and the engine sent trending products or
        /// categories). Instant Engage is turned on in the Workbench under Keyword Search › Instant Engage.
        /// </summary>
        [JsonIgnore]
        public bool IsInstantEngage => Products.Exists(p => p.IsRecommended) || Categories.Exists(c => c.IsRecommended);
        /// <summary>Everything else HawkSearch sent.</summary>
        [JsonExtensionData]
        public Dictionary<string, JsonElement>? Extra { get; set; }
    }

    /// <summary>A product or content suggestion.</summary>
    public class AutocompleteItem
    {
        /// <summary>Name (may contain HTML highlighting).</summary>
        public string? ProductName { get; set; }
        /// <summary>Content suggestions: the title.</summary>
        public string? Value { get; set; }
        /// <summary>SKU.</summary>
        public string? Sku { get; set; }
        /// <summary>
        /// The suggestion's link. Often empty in HawkSearch's answer: use <see cref="Link"/>, which falls back to
        /// the document's url field.
        /// </summary>
        public string? Url { get; set; }
        /// <summary>Thumbnail.</summary>
        [JsonConverter(typeof(ThumbConverter))]
        public AutocompleteThumb? Thumb { get; set; }
        /// <summary>HawkSearch's ready-made HTML for the suggestion.</summary>
        public string? Html { get; set; }
        /// <summary>The full result (when DisplayFullResponse is on).</summary>
        public SearchResult? Results { get; set; }
        /// <summary>True for an Instant Engage trending product (track its click with AutocompleteTrendingItemClickAsync).</summary>
        public bool IsRecommended { get; set; }

        /// <summary>
        /// The item's unique id, for tracking: the result's DocId, else the first of <paramref name="fields"/> that has
        /// a value (default "id", then "key"). Autocomplete answers usually leave DocId empty, so name your engine's
        /// unique id field when it is called something else. Needs DisplayFullResponse (the default).
        /// </summary>
        public string? GetItemId(params string[] fields)
        {
            if (!string.IsNullOrEmpty(Results?.DocId)) return Results!.DocId;
            foreach (var field in fields.Length > 0 ? fields : DefaultIdFields)
            {
                var value = Results?.Document.GetValue(field);
                if (!string.IsNullOrEmpty(value)) return value;
            }
            return null;
        }

        private static readonly string[] DefaultIdFields = { "id", "key" };

        /// <summary>The name to show, as plain text (HTML removed).</summary>
        public string Title => AutocompleteText.Plain(ProductName ?? Value);

        /// <summary>The address to link to: <see cref="Url"/>, or the document's "url" field when Url is empty.</summary>
        public string? Link => !string.IsNullOrWhiteSpace(Url) ? Url : Results?.Document.GetValue("url");
    }

    /// <summary>A suggestion's thumbnail.</summary>
    public class AutocompleteThumb
    {
        /// <summary>Image address.</summary>
        public string? Url { get; set; }
        /// <summary>Alt text.</summary>
        public string? AltText { get; set; }
    }

    /// <summary>A category suggestion.</summary>
    public class AutocompleteCategory
    {
        /// <summary>Label (may contain HTML highlighting).</summary>
        public string? Value { get; set; }
        /// <summary>Link.</summary>
        public string? Url { get; set; }
        /// <summary>The facet field the category belongs to.</summary>
        public string? FieldQSName { get; set; }
        /// <summary>The facet value.</summary>
        public string? FieldQSValue { get; set; }
        /// <summary>True for an Instant Engage trending category (track its click with AutocompleteTrendingCategoryClickAsync).</summary>
        public bool IsRecommended { get; set; }
        /// <summary>Everything else HawkSearch sent.</summary>
        [JsonExtensionData]
        public Dictionary<string, JsonElement>? Extra { get; set; }
        /// <summary>The label as plain text.</summary>
        public string Title => AutocompleteText.Plain(Value);
    }

    /// <summary>A popular search.</summary>
    public class AutocompletePopular
    {
        /// <summary>Label, with the typed part in &lt;b&gt;.</summary>
        public string? Value { get; set; }
        /// <summary>
        /// HawkSearch's link for it. On many engines this points at the Workbench preview: link to your own search
        /// page with <see cref="Keyword"/> instead.
        /// </summary>
        public string? Url { get; set; }
        /// <summary>The keyword, URL-encoded (missing on some engines).</summary>
        public string? RawValue { get; set; }
        /// <summary>The keyword to search for: RawValue decoded, or the label without HTML.</summary>
        public string Keyword => !string.IsNullOrEmpty(RawValue) ? Uri.UnescapeDataString(RawValue!.Replace("+", " ")) : AutocompleteText.Plain(Value);
    }

    internal static class AutocompleteText
    {
        private static readonly Regex Tags = new Regex("<[^>]*>", RegexOptions.Compiled);

        internal static string Plain(string? html) =>
            string.IsNullOrEmpty(html) ? "" : System.Net.WebUtility.HtmlDecode(Tags.Replace(html, "")).Trim();
    }

    /// <summary>HawkSearch sends Thumb as an object ({Url, AltText}) or, on some engines, as an &lt;img&gt; HTML string.</summary>
    internal sealed class ThumbConverter : JsonConverter<AutocompleteThumb?>
    {
        private static readonly Regex Src = new Regex("src\\s*=\\s*['\"]([^'\"]+)['\"]", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex Alt = new Regex("alt\\s*=\\s*['\"]([^'\"]*)['\"]", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public override AutocompleteThumb? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            switch (reader.TokenType)
            {
                case JsonTokenType.Null:
                    return null;
                case JsonTokenType.String:
                    var s = reader.GetString() ?? "";
                    var src = Src.Match(s);
                    if (src.Success) return new AutocompleteThumb { Url = src.Groups[1].Value, AltText = Alt.Match(s) is { Success: true } a ? a.Groups[1].Value : null };
                    return string.IsNullOrWhiteSpace(s) ? null : new AutocompleteThumb { Url = s };
                case JsonTokenType.StartObject:
                    using (var doc = JsonDocument.ParseValue(ref reader))
                    {
                        string? Prop(string name)
                        {
                            foreach (var p in doc.RootElement.EnumerateObject())
                                if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.String) return p.Value.GetString();
                            return null;
                        }
                        return new AutocompleteThumb { Url = Prop("Url"), AltText = Prop("AltText") };
                    }
                default:
                    reader.Skip();
                    return null;
            }
        }

        public override void Write(Utf8JsonWriter writer, AutocompleteThumb? value, JsonSerializerOptions options)
        {
            if (value == null) { writer.WriteNullValue(); return; }
            writer.WriteStartObject();
            writer.WriteString("Url", value.Url);
            writer.WriteString("AltText", value.AltText);
            writer.WriteEndObject();
        }
    }
}
