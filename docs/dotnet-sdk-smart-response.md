# Smart Response

Smart Response writes a short AI answer to the visitor's search and shows it above the results, with the products the answer is about. It comes from HawkSearch's assistant service, not from the search API. `HawkSearch.Sdk` asks for it with `client.SmartResponse`: the whole answer at once, or as it's written, to pass on to the page.

> **Version 1.2.0 or later** of `HawkSearch.Sdk`. Answers that follow the visitor's facets (the `SearchRequest` overloads) need **1.3.0**.

The web sample in the [SDK repository](https://github.com/hawksearch/dotnet-sdk) shows it on its search page (B2B Demo engine): run it and search for "breaker for a 200 amp panel".

## Before you start

You need a Smart Response agent for your engine: it holds the instructions the answer is written with. Agents are set up in e360; ask your HawkSearch contact if you don't have one. Add two values to the SDK's settings:

| Setting | Example | What it is |
| --- | --- | --- |
| `SmartResponse.AccountId` | `e3662` | Your engine's client group ID: in the Workbench, your profile icon > **Engine Info**. |
| `SmartResponse.AgentId` | `00216b57512d4c1390f7fe51ec226241` | The Smart Response agent. |
| `SmartResponse.ApiUrl` | `https://assistant-prod.hawksearch.net/` | The assistant service. This is the default. |
| `SmartResponse.SearchEndpoint` | `https://searchapi-test.hawksearch.net` | The search API the service searches. Leave it out for production engines. |

In `appsettings.json`, next to your other HawkSearch settings:

```json
"HawkSearch": {
  "Engine": "b2bdemosite",
  "ClientGuid": "245df0f1809f40058410e18cd04287c6",
  "SmartResponse": {
    "AccountId": "e3662",
    "AgentId": "00216b57512d4c1390f7fe51ec226241"
  }
}
```

`services.AddHawkSearch(o => builder.Configuration.GetSection("HawkSearch").Bind(o))` reads them with the rest. These IDs are not secret (the JavaScript SDKs use them in the browser), and Smart Response needs no API key.

## Ask for the whole answer

```csharp
using HawkSearch.Sdk.SmartResponse;

SmartResponseAnswer answer = await hawk.SmartResponse.AskAsync("breaker for a 200 amp panel");

Console.WriteLine(answer.Recommendation);           // the answer, as text ("" when the search finds nothing)
foreach (SmartResponseItem item in answer.Results)  // the items the answer is about
{
    Console.WriteLine($"{item.GetField("name")}  {item.GetField("url")}  ({item.Reason})");
}
```

`GetField` gives a field's first value: every field in `item.Document` is a list, as in search results.

## Answer the search the visitor sees

On a search page with facets, pass the search too: the same `SearchRequest` you gave `Search.SearchAsync`. The answer then only uses items that match the visitor's facets (1.3.0):

```csharp
var search = new SearchRequest
{
    Keyword = "breaker",
    FacetSelections = new() { ["manufacturer_name"] = new() { "Murray" } },
};
SmartResponseAnswer murray = await hawk.SmartResponse.AskAsync("breaker", search);   // a Murray breaker
```

The SDK sends it as `searchRequestJson` and leaves out the page number, page size and sort: those don't change the answer. An answer takes a few seconds, so don't make a page wait for `AskAsync` before it shows the results. Use it for background work, or stream the answer as below.

## Stream it to the search page

`StreamAsync` gives the answer as it's written: `Text` updates (`Delta` is a few words, `Answer` everything so far), then one `Results` update with the items, then `Done`:

```csharp
await foreach (SmartResponseUpdate update in hawk.SmartResponse.StreamAsync(keyword, cancellationToken))
{
    if (update.Kind == SmartResponseUpdateKind.Text) Console.Write(update.Delta);
}
```

`StreamAsync(keyword, search, cancellationToken)` takes the visitor's search the same way.

The web sample sends the results page as usual and lets the browser fetch the answer afterwards from its own endpoint, which passes each update on as a [server-sent event](https://developer.mozilla.org/docs/Web/API/Server-sent_events). The visitor sees the results at once and the answer appearing a second or two later. The browser calls the endpoint with the page's keyword and facets (`?q=breaker&f.manufacturer_name=Murray`), and the endpoint builds the same search request as the page (`SearchModel.FacetsFrom` reads the facets from the address). In `Program.cs`:

```csharp
// Smart Response for the search page (called by wwwroot/smart-response.js with the page's own query string). Sends the
// answer to the browser as it's written, as server-sent events: "text" (a few words), "results" (the items it's about),
// then "done" (or "failed"). The visitor's facets go with it, so the answer only uses items that match them.
app.MapGet("/api/smart-response", async (string? q, HawkSearchClient hs, HttpContext http, ILogger<Program> log, CancellationToken ct) =>
{
    http.Response.ContentType = "text/event-stream";
    http.Response.Headers.CacheControl = "no-cache";
    async Task Send(string name, object data)
    {
        await http.Response.WriteAsync($"event: {name}\ndata: {System.Text.Json.JsonSerializer.Serialize(data)}\n\n", ct);
        await http.Response.Body.FlushAsync(ct);
    }

    var keyword = q?.Trim() ?? "";
    if (keyword.Length < 3 || hs.Options.SmartResponse == null) { await Send("done", new { }); return; }
    try
    {
        var facets = WebSample.Pages.SearchModel.FacetsFrom(http.Request.Query);
        var search = new SearchRequest { Keyword = keyword, FacetSelections = facets.Count > 0 ? facets : null };
        await foreach (var update in hs.SmartResponse.StreamAsync(keyword, search, ct))
        {
            if (update.Kind == SmartResponseUpdateKind.Text) await Send("text", new { delta = update.Delta });
            else if (update.Kind == SmartResponseUpdateKind.Results)
                await Send("results", update.Results.Take(3).Select(i => new
                {
                    title = System.Net.WebUtility.HtmlDecode(i.GetField("name") ?? ""), // this engine's names contain &reg; etc.
                    href = i.GetField("url"),
                    image = i.GetField("imageurl"),
                    price = i.GetField("price"),
                    reason = i.Reason,
                }));
            else await Send("done", new { });
        }
    }
    catch (OperationCanceledException) when (ct.IsCancellationRequested) { } // the visitor left the page
    catch (Exception e)
    {
        // The results are already on the page: log it and leave the answer out
        log.LogWarning(e, "Smart Response failed");
        await Send("failed", new { });
    }
});
```

On the search page (`Pages/Search.cshtml`), an empty card where the answer should go, shown only for keyword searches (`ShowSmartResponse` checks the settings, the keyword's length and that the page isn't a landing page):

```cshtml
@if (Model.ShowSmartResponse)
{
    @* Smart Response: wwwroot/smart-response.js fills this in from /api/smart-response once the page is shown *@
    <section class="smart-response" id="smart-response" hidden aria-live="polite">
        <h2 class="smart-response__title">Smart Response</h2>
        <div class="smart-response__body"><p class="smart-response__wait">Finding an answer for “@Model.Keyword”…</p></div>
        <ul class="smart-response__items"></ul>
    </section>
    <script src="~/smart-response.js" asp-append-version="true" defer></script>
}
```

`wwwroot/smart-response.js` reads the events and fills in the card. It keeps finished answers for the browser tab (`sessionStorage`), so moving to page 2 or changing the sort shows the same answer without asking again:

```js
// Smart Response on the search page: shows the answer from /api/smart-response (Program.cs) as it's written.
(() => {
    const box = document.getElementById('smart-response');
    if (!box) return;
    const body = box.querySelector('.smart-response__body');
    const list = box.querySelector('.smart-response__items');

    // The search the answer is about: the keyword and the selected facets (f.<field>=<value>) from this page's address.
    // Paging and sorting don't change the answer, so they're left out.
    const params = new URLSearchParams(location.search);
    const search = new URLSearchParams([...params].filter(([key]) => key === 'q' || key.startsWith('f.')));
    search.sort();
    // An answer already shown in this tab (for example before moving to page 2) is shown again without asking
    const cacheKey = 'smart-response:' + search;
    const cached = JSON.parse(sessionStorage.getItem(cacheKey) || 'null');

    let answer = '';
    let items = [];
    box.hidden = false;

    // Paragraphs, with the agent's **bold** words in bold. Text only: the answer is never used as HTML.
    const showText = () => body.replaceChildren(...answer.split(/\n{2,}/).map((paragraph) => {
        const p = document.createElement('p');
        paragraph.split(/\*\*(.+?)\*\*/g).forEach((part, i) => p.append(i % 2 ? Object.assign(document.createElement('strong'), { textContent: part }) : part));
        return p;
    }));
    const showItems = () => list.replaceChildren(...items.map((item) => {
        const a = Object.assign(document.createElement('a'), { href: item.href || '#', title: item.reason || '' });
        if (item.image) a.append(Object.assign(document.createElement('img'), { src: item.image, alt: '' }));
        a.append(Object.assign(document.createElement('span'), { textContent: item.title }));
        if (item.price) a.append(Object.assign(document.createElement('b'), { textContent: '$' + item.price }));
        const li = document.createElement('li');
        li.append(a);
        return li;
    }));

    if (cached) {
        ({ answer, items } = cached);
        showText();
        showItems();
        return;
    }

    const source = new EventSource('/api/smart-response?' + search);
    // Close on the last event, and on any error: an EventSource would otherwise connect again and again
    const stop = (complete) => {
        source.close();
        if (!answer) box.hidden = true; // nothing to say (or it failed): the results are still there
        else if (complete) sessionStorage.setItem(cacheKey, JSON.stringify({ answer, items }));
    };
    source.addEventListener('text', (e) => {
        answer += JSON.parse(e.data).delta;
        showText();
    });
    source.addEventListener('results', (e) => {
        items = JSON.parse(e.data);
        showItems();
    });
    source.addEventListener('done', () => stop(true));
    source.addEventListener('failed', () => stop(false));
    source.onerror = () => stop(false);
})();
```

And its styles, in `wwwroot/site.css`:

```css
/* Smart Response (Pages/Search.cshtml, wwwroot/smart-response.js) */
.smart-response { margin: 0 0 24px; padding: 20px 24px; border: 1px solid #d9d4ff; border-radius: 24px; background: linear-gradient(180deg, #f6f4ff, #fff); line-height: 1.55; }
.smart-response[hidden] { display: none; }
.smart-response__title { display: flex; align-items: center; gap: 8px; margin: 0 0 8px; font-size: 16px; }
.smart-response__title::before { content: '✦'; color: var(--peri); }
.smart-response p { margin: 0 0 10px; }
.smart-response__wait { color: #5f6b7a; animation: smart-response-pulse 1.4s ease-in-out infinite; }
@keyframes smart-response-pulse { 50% { opacity: .45; } }
.smart-response__items { display: grid; grid-template-columns: repeat(auto-fill, minmax(300px, 1fr)); gap: 12px; margin: 12px 0 0; padding: 0; list-style: none; }
.smart-response__items:empty { display: none; }
.smart-response__items a { display: flex; align-items: center; gap: 12px; height: 100%; padding: 10px 12px; border: 1px solid var(--line); border-radius: 16px; background: #fff; text-decoration: none; font-size: 14px; }
.smart-response__items a:hover { border-color: var(--peri); }
.smart-response__items img { width: 48px; height: 48px; object-fit: contain; flex: none; }
.smart-response__items span { flex: 1; display: -webkit-box; -webkit-line-clamp: 3; -webkit-box-orient: vertical; overflow: hidden; }
.smart-response__items b { white-space: nowrap; }
```

## Good to know

- **The answer follows the facets.** Each new combination of keyword and facets is a new AI request, which takes a few seconds. Paging and sorting reuse the answer.
- **The answer never holds up the page.** The results are sent first; if Smart Response fails, the endpoint logs it and the card disappears.
- **The wording comes from the agent.** Tone, length and what to do when nothing fits are part of the agent's instructions in e360, not your code. Some agents mark words as `**bold**`: the script shows those in bold and everything else as plain text (never as HTML).
- **The product fields** are this engine's: `name`, `url`, `imageurl` and `price`. Use your engine's field names in the endpoint.
- **Tracking:** track the search as usual ([Tracking](dotnet-sdk-tracking)). There's no separate tracking event for Smart Response.
- **Errors:** a wrong agent or account ID throws `HawkSearchException` with the service's message in `ResponseBody` (for example `{"error":"agent not found"}`, HTTP 404). Missing settings throw `InvalidOperationException` before any call is made.

## The request

Smart Response is one call to the assistant service with `"action": "smartResponse"`. The SDK sends it for you; to try it in any terminal:

```shell
curl -s -X POST "https://assistant-prod.hawksearch.net/invocations" \
  -H "Content-Type: application/json" \
  -d '{"accountId":"e3662","agentId":"00216b57512d4c1390f7fe51ec226241","action":"smartResponse","stream":false,"query":"breaker for a 200 amp panel"}'
```

| Field | Required | What it is |
| --- | --- | --- |
| `accountId` | Yes | Your engine's client group ID. |
| `agentId` | Yes | The Smart Response agent. |
| `action` | Yes | `"smartResponse"`. |
| `query` | Yes | The visitor's search. The service runs the search itself. |
| `stream` | No | `true` sends the answer a few words at a time as it's written (server-sent events), so the visitor sees it start at once. `false` sends it whole. |
| `searchEndpoint` | No | The search API the service searches. Leave it out for production; `https://searchapi-test.hawksearch.net` for an engine on test. |
| `searchRequestJson` | No | The search the visitor sees, as the Search API takes it: `{ "ClientGuid": "…", "Keyword": "breaker", "FacetSelections": { "manufacturer_name": ["Murray"] } }`. The answer then only uses items that match the visitor's facets. A JSON object, not a string. Rapid UI 8 sends it too. |

With `"stream": false` the answer is one JSON object:

| Field | What it is |
| --- | --- |
| `recommendation` | The answer, as text. Empty when the search finds nothing. |
| `Results` | The items the answer is about: `DocId`, `reason` (why it was picked) and `Document`, the item's fields. Every field is a list: the name is `Document.name[0]`. |
| `reasoning` | Why the agent answered as it did. Not meant for visitors. |

With `"stream": true` the same arrives as events: `session`, then many `text` events (`{"delta": "a few words"}`), then `Results` (`{"Results": [...]}`), then `done`.

## Moving from genai.bridgeline.com

Older pages call `https://genai.bridgeline.com/api/smartresponse`, the earlier Smart Response service. Use the assistant service instead. The agent stays the same; the request changes:

| Before (genai.bridgeline.com) | Now (assistant service) |
| --- | --- |
| `POST https://genai.bridgeline.com/api/smartresponse` | `POST https://assistant-prod.hawksearch.net/invocations` |
| `clientGroupId` | `accountId` (same value) |
| `agentId` | `agentId` (same value) |
| `clientGuid` | Not needed. |
| | `"action": "smartResponse"` |
| `query` | `query` |
| Answer: `recommendation` | `recommendation` |
| Products: `product` (`name`, `url`, `image_url`) | `Results[].Document` (your index fields, as lists) |

## Related

- [Smart Response](https://developerdocs.hawksearch.com/docs/smart-response-types): what Smart Response is and the kinds of answers.
- [Assistant](dotnet-sdk-assistant): the AI chat in the corner of the page, for longer questions.
- [Searching operations](dotnet-sdk-searching-operations): the search the answer sits next to.
