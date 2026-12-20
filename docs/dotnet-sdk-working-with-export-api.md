# Working with Export API

> **The Exporter is retired.** It was part of the older `Hawksearch.NET.SDK` package and isn't in `HawkSearch.Sdk` 1.0. To send your data to HawkSearch, use the Indexing API: see [Indexing operations](dotnet-sdk-indexing-operations).

## What the Exporter was

`Hawksearch.NET.SDK` included an Exporter, built for the Sitefinity and Kentico connectors. It wrote your content to text files for HawkSearch's older feed-based import, and could upload them by FTP:

| File | Held |
| --- | --- |
| `items.txt` | Products: id, name, URL, image, prices, SKU, descriptions |
| `content.txt` | Pages and other content: id, title, URL, image, text |
| `attributes.txt` | Extra fields, one row per item, field and value |
| `hierarchy.txt` | The category tree: id, name, parent |

Its pieces were `IExporter.Export(ExportInfo)`, which returned an `ExportResult` (status, message, durations), `ExportType.Full` or `ExportType.Delta`, `SubmitDocument` items from a CMS-specific data loader, and an `ExportScheduler` for scheduled runs. Deltas marked each item with an action: `A` (add), `U` (update) or `D` (delete).

## Moving to the Indexing API

The Indexing API replaces the files. Items go straight into a new index, which is switched on only when it's complete, so there are no files to write, upload or schedule an import for.

| Exporter | HawkSearch.Sdk |
| --- | --- |
| Full export (`ExportType.Full`) | A full refresh: `CreateIndexAsync`, `IndexItemsAsync`, `SetCurrentIndexAsync` ([steps](dotnet-sdk-indexing-operations#2-a-full-refresh)) |
| Delta export (`ExportType.Delta`), action `A` or `U` | `UpdateItemsAsync` on the current index |
| Delta export, action `D` | `DeleteItemsAsync` on the current index |
| `SubmitDocument` with `IdentityField` and `SubmitField`s | `IndexDocument` with `.Set(field, values)` |
| `AttributeField` (attributes.txt) | An ordinary field: create it with `Fields.CreateMissingFieldsAsync`, then `.Set` it |
| `hierarchy.txt` | `UpsertHierarchiesAsync` and `RebuildHierarchiesAsync` |
| `ExportScheduler` | Your own scheduler (a hosted service, Hangfire, Windows Task Scheduler, the CMS's scheduled tasks) |
| `ExportResult` | `IndexingResult` (`Stored`, `Failed`, `Errors`, `IgnoredFields`) |

Field names in the files (`unique_id`, `name`, `url_detail`, `price_retail` …) became fields on the engine. Keep using the same names when you index, so the engine's facets, sorting and result templates keep working.

Sites whose connector was built on the old package (Sitefinity, Kentico) keep working with it: this change only affects code you write against the SDK.
