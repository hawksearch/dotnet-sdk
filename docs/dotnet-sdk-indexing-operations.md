# Indexing operations

Indexing sends your products and content to HawkSearch. It needs the engine's **API key** (`HawkSearchOptions.ApiKey`): run it on a server or in a scheduled job, never in a web page.

```csharp
using HawkSearch.Sdk;
using HawkSearch.Sdk.Fields;
using HawkSearch.Sdk.Indexing;
using HawkSearch.Sdk.Search;   // for the search check
```

## How HawkSearch indexes

- An engine has one or more **indexes**. One of them is the **current** index: the one searches use.
- A full refresh builds a **new** index next to the current one, fills it, checks it, and then makes it current. Visitors keep searching the old index until the switch, and nothing is lost if the run fails halfway.
- Small changes between full refreshes (a price, a new product) go straight into the current index with `UpdateItemsAsync` and `DeleteItemsAsync`.
- Every field you send must exist on the engine. HawkSearch **drops unknown fields without an error**, so create fields first and check `IgnoredFields`.

## 1. Fields

```csharp
var fields = new[]
{
    Field.Create("id", "ID", primaryKey: true),
    Field.Create("title", "Title", searchable: true, sortable: true),
    Field.Create("description", "Description", searchable: true),
    Field.Create("url", "URL"),
    Field.Create("image", "Image"),
    Field.Create("price", "Price", type: "Decimal", sortable: true),
    Field.Create("category", "Category"),
    Field.Create("brand", "Brand", searchable: true),
};

var created = await hawk.Fields.CreateMissingFieldsAsync(fields);   // names of the fields it created
```

- `CreateMissingFieldsAsync` only creates fields the engine doesn't have. It never changes or deletes existing fields: their settings stay as they are in the Workbench.
- `searchable: true` makes a field's text match keywords. Don't make every field searchable: it makes results less relevant and the index bigger.
- Facets, sorting sets and other search settings are made in the Workbench.
- `GetFieldsAsync()` lists the engine's fields; `GetFieldAsync(name)` returns one, or null.

## 2. A full refresh

### The easy way: RebuildAsync

`RebuildAsync` runs the whole safe sequence in one call: the steps our own connectors use.

```csharp
var result = await hawk.Indexing.RebuildAsync(documents, new RebuildOptions
{
    Hierarchies = categories,      // optional: the category tree
    MinimumItems = 40_000,         // refuse to switch if a broken export sends far fewer items
});

Console.WriteLine($"{result.Indexing.Stored} items in {result.IndexName}, search finds {result.SearchCount}");
```

What it does, in order:

1. Deletes leftover non-current indexes (an engine holds 2). It never touches the current one.
2. Creates a new index and sends the hierarchy, then the items, in batches.
3. Checks that HawkSearch stored every item sent, rejected none, and stored at least `MinimumItems`.
4. Rebuilds the new index and switches search to it.
5. Searches it. If search doesn't find items within 3 minutes, it switches back to the previous index.
6. Keeps the previous index as a fallback until the next rebuild.

If a step fails, it throws `RebuildException`, with `Step`, the `Result` so far and the cause. Search keeps using the index it had: until step 4 nothing visitors see has changed, and a new index that failed its checks is deleted.

| Option | Default | What it does |
| --- | --- | --- |
| `Hierarchies` | none | Hierarchy entries, sent and rebuilt before the items. |
| `MinimumItems` | 1 | Fewest items that may replace the live index. Set it near your catalogue's size. |
| `FailOnIgnoredFields` | false | Fail when HawkSearch dropped fields the engine doesn't have (otherwise listed in `result.Indexing.IgnoredFields`). |
| `SetCurrent` | true | False: build and check the new index but don't switch to it (a test run). |
| `CheckSearch` | true | Search after the switch and switch back if nothing is found. |
| `RequireExactSearchCount` | false | Also require the search count to equal the items stored. Leave it off if visibility rules, tabs or variants change the count. |
| `SearchCheckTimeout` | 3 minutes | How long to wait for search to answer. A brand-new engine needs a moment for its first index. |
| `DeleteFailedIndex` | true | Delete a new index that failed its checks. |

Pass an `IProgress<RebuildProgress>` to log each step. Create the engine's fields first (section 1). `RebuildAsync` sends items but doesn't create fields.

### Step by step

The same sequence by hand, if you need to change it:

```csharp
// 0. Make room: an engine holds 2 indexes
var live = await hawk.Indexing.GetCurrentIndexAsync();
foreach (var name in await hawk.Indexing.GetIndexesAsync())
    if (name != live) await hawk.Indexing.DeleteIndexAsync(name);

// 1. A new, empty index
var indexName = await hawk.Indexing.CreateIndexAsync();

// 2. Category tree (if you use a hierarchical facet)
await hawk.Indexing.UpsertHierarchiesAsync(indexName, categories.Select(c => new Hierarchy
{
    HierarchyId = c.Id,
    Name = c.Name,
    ParentHierarchyId = c.ParentId ?? "0",
    SortOrder = c.Position,
}));
await hawk.Indexing.RebuildHierarchiesAsync(indexName);

// 3. The items
var documents = products.Select(p => new IndexDocument()
    .Set("id", p.Id)
    .Set("title", p.Name)
    .Set("description", p.Description)
    .Set("url", p.Url)
    .Set("image", p.ImageUrl)
    .Set("price", p.Price.ToString(CultureInfo.InvariantCulture))
    .Set("category", p.CategoryIds)          // several values
    .Set("brand", p.Brand));

var progress = new Progress<IndexingResult>(r => Console.WriteLine($"{r.Stored} stored"));
var result = await hawk.Indexing.IndexItemsAsync(indexName, documents, progress);

// 4. Check before switching
if (result.IgnoredFields.Count > 0)
    Console.WriteLine("Not on the engine, dropped: " + string.Join(", ", result.IgnoredFields));
result.ThrowIfFailed();                       // stop if any item was rejected
if (result.Stored != products.Count) throw new Exception("Not every item was stored.");

// 5. Rebuild, make it current, and check search answers (keep `live` to switch back to)
await hawk.Indexing.RebuildAllAsync(indexName);
await hawk.Indexing.SetCurrentIndexAsync(indexName);
var check = await hawk.Search.SearchAsync(new SearchRequest { Keyword = "" });
if (check.Pagination.NofResults == 0 && live != null) await hawk.Indexing.SetCurrentIndexAsync(live);
```

Notes:

- `IndexDocument.Set` takes one value or several. Empty and null values are left out. Every value is text: format numbers and dates with `CultureInfo.InvariantCulture`.
- `IndexItemsAsync` sends the items in batches (at most 125 items and 4 MB each; see `IndexingBatchSize` and `IndexingBatchBytes`) and adds up the results. Pass any `IEnumerable`: a large catalogue can be streamed from your database.
- `IndexingResult`: `Stored` (succeeded plus warnings), `Failed`, `Errors` (HawkSearch's messages), `IgnoredFields`, `Batches`.
- An engine holds **2 indexes**: the current one and one more. Delete leftover non-current indexes (`GetIndexesAsync()`) before creating a new one, or creating fails. `DeleteIndexAsync` refuses to delete the current index.
- A new index can't be searched until it is current, so check what `IndexItemsAsync` reports before switching.
- `RebuildAllAsync(indexName)` rebuilds an index's search data (autocomplete and related searches). Run it before switching to a new index.

## Product variants

Put variants (sizes, colours) inside their parent with `SetVariants`, so a search returns one product:

```csharp
var shirt = new IndexDocument()
    .Set("id", "SHIRT-1")
    .Set("title", "Oxford Shirt")
    .SetVariants(new[]
    {
        new IndexDocument().Set("id", "SHIRT-1-S-BLUE").Set("size", "S").Set("color", "Blue"),
        new IndexDocument().Set("id", "SHIRT-1-M-BLUE").Set("size", "M").Set("color", "Blue"),
    });
```

Variant fields must exist on the engine as child fields.

## 3. Changes between full refreshes

```csharp
var current = await hawk.Indexing.GetCurrentIndexAsync();

// Add or change items: send the id plus only the fields that changed (a new id adds the item)
var update = await hawk.Indexing.UpdateItemsAsync(current!, changedDocuments);
update.ThrowIfFailed();

// Remove items
await hawk.Indexing.DeleteItemsAsync(current!, new[] { "119975", "119976" });
```

Run them from your save and delete events, or from a job every few minutes that picks up what changed since its last run.

## Hierarchies

| Method | What it does |
| --- | --- |
| `UpsertHierarchiesAsync(index, entries)` | Adds or changes entries (sent 125 at a time). |
| `GetHierarchiesAsync(index)` | Lists the entries. |
| `DeleteHierarchiesAsync(index, ids)` | Removes entries. |
| `DeleteAllHierarchiesAsync(index)` | Removes every entry. |
| `RebuildHierarchiesAsync(index)` | Applies the changes. Call it after upserting or deleting. |

Items refer to an entry by its `HierarchyId` in the hierarchical field (for example `category`).

## Index methods

| Method | Returns |
| --- | --- |
| `GetIndexesAsync()` | All index names (empty for a new engine). |
| `GetCurrentIndexAsync()` | The current index, or null. |
| `CreateIndexAsync()` | The new index's name. |
| `SetCurrentIndexAsync(name)` | Makes it current. |
| `DeleteIndexAsync(name)` | Deletes it (not the current one). |
