# Assistant

The HawkSearch Assistant is an AI chat that answers questions, searches your index and shows products. It's a browser widget, [`@bridgeline-digital/hawkai-assistant`](https://www.npmjs.com/package/@bridgeline-digital/hawkai-assistant), so it isn't part of this SDK: your pages load it with a script tag. On server-rendered search pages you can still connect the two: the page tells the assistant what the visitor searched for, and the assistant can open a new search.

The web sample in the [SDK repository](https://github.com/hawksearch/dotnet-sdk) has the assistant on every page, in the sample's own look (add `?look=dashboard` to an address to see the look set in the dashboard). The code below comes from it.

## Before you start

You need an assistant (agent) for your engine. Assistants are created in the HawkSearch dashboard under **HawkAI > Assistants** (see [Installing Your Assistant](https://developerdocs.hawksearch.com/docs/installing-your-assistant)). Its **Edit** page ends with embed code holding the three values the widget needs:

| Setting | Example | What it is |
| --- | --- | --- |
| `apiUrl` | `https://assistant-prod.hawksearch.net` | The assistant service. |
| `accountId` | `e3662` | Your HawkAI account. |
| `agentId` | `78d63a0b-c662-44dc-bae0-1ea9ab0b43da` | The assistant. |

These are public, like the Client GUID: they're fine in a page. Keep them in configuration, next to the SDK's settings:

```json
"Assistant": {
  "ApiUrl": "https://assistant-prod.hawksearch.net",
  "AccountId": "<your account ID>",
  "AgentId": "<your agent ID>"
}
```

Everything else (heading, logo, colors, first message, prompt buttons) comes from the assistant's settings in the dashboard, unless you override it.

## Add it to the layout

In `Pages/Shared/_Layout.cshtml` (or your MVC layout), at the end of `<body>`. The IDs go into the page as JSON, the widget's script loads from the CDN, and a small script of your own starts it:

```cshtml
@inject IConfiguration Configuration
@{
    var assistant = Configuration.GetSection("Assistant");
}
…
@if (!string.IsNullOrWhiteSpace(assistant["AccountId"]))
{
    <script type="application/json" id="assistant-config">@Html.Raw(System.Text.Json.JsonSerializer.Serialize(new { apiUrl = assistant["ApiUrl"], accountId = assistant["AccountId"], agentId = assistant["AgentId"] }))</script>
    @* Pin the version you tested with. Without it, every page view loads the newest release. *@
    <script src="https://cdn.jsdelivr.net/npm/@@bridgeline-digital/hawkai-assistant@1.2.0/dist/hawkai-assistant.js"></script>
    <script src="~/assistant.js" asp-append-version="true"></script>
}
```

`@@` writes a single `@` in Razor. `JsonSerializer` escapes `<` and `>`, so the values can't close the script tag.

`wwwroot/assistant.js`, the smallest version:

```js
(() => {
    const assistant = window.HawkAI?.Assistant;
    const configTag = document.getElementById('assistant-config');
    if (!assistant || !configTag) return;

    assistant.initialize({
        ...JSON.parse(configTag.textContent),
        // Which of your index's fields the product cards in the chat read
        ui: { hawkSearchFieldMappings: { title: 'name', imageUrl: 'imageurl' } },
    });
})();
```

That's a working assistant on every page, in the look set in the dashboard. The product cards read the fields `title`, `url`, `imageUrl` and `price`; map them when your index names them differently. On the B2B Demo engine (fields `name` and `imageurl`), cards without the mapping showed only a price.

## Make it look like your site

Settings under `ui` win over the dashboard's. The widget lives in a shadow root, so your site's CSS can't reach it: put CSS in `ui.styles`, using the widget's class names. The sample's look:

```js
const siteLook = {
    heading: 'Product assistant',
    logoUrl: '/img/hawksearchiconwhite.png',
    theme: 'light', // 'auto' (the default) follows the visitor's dark mode
    colors: { primary: { default: '#f96d30', hover: '#f75318' } },
    styles: `
        :host, button, input, textarea { font-family: Urbanist, system-ui, sans-serif; }
        .hawkai-assistant__window__header { background: #000043; color: #fff; }
        .hawkai-assistant__window__title { color: #fff; font-weight: 700; }
        .hawkai-assistant__window__header-button { color: #fff; }
        .hawkai-assistant__trigger { background: #000043; color: #fff; }
        .hawkai-assistant__message__bubble--user { background: #000043; color: #fff; border-radius: 18px; }
        .hawkai-assistant__prompt-options__button { border-radius: 999px; }
    `,
};

assistant.initialize({ ...config, ui: { ...siteLook, hawkSearchFieldMappings: { /* … */ } } });
```

`ui.styles` replaces any custom CSS saved in the dashboard. The class names and every `ui` setting are listed in [Embedding Your Assistant](https://developerdocs.hawksearch.com/docs/embedding-your-assistant); the [React SDK's Assistant page](react-sdk-assistant#make-it-look-like-your-site) has a table of the main classes.

## Connect it to the search page

### Tell the assistant what the visitor is looking at

`setContext` adds facts to every question sent after it, so "which of these is cheapest?" means the results on the page. The server knows the search, so write it into the search page:

```cshtml
<script type="application/json" id="assistant-context">@Html.Raw(System.Text.Json.JsonSerializer.Serialize(new
{
    page = Model.IsLanding ? "Landing page: " + Model.Heading : "Search results",
    keyword = Model.IsLanding ? "" : Model.Keyword ?? "",
    filters = Model.Selected,
    totalResults = r.Pagination.NofResults,
    shownResults = r.Results.Take(12).Select(x => System.Net.WebUtility.HtmlDecode(x.Document.GetValue("name") ?? x.DocId)),
}))</script>
```

and hand it over once the widget has started:

```js
const ready = assistant.initialize({ /* … */ });
const contextTag = document.getElementById('assistant-context');
const context = contextTag ? JSON.parse(contextTag.textContent) : null;
ready.then(() => assistant.setContext(context ?? { page: document.title }));
```

Keep the context small: names, not whole results. Use your own field for the name (`name` on the B2B Demo engine).

### Ask about this search

A button on the search page that hands the visitor's keyword to the assistant. `sendMessage` opens the chat and sends the question:

```js
document.querySelector('[data-ask-assistant]')?.addEventListener('click', () => {
    ready.then(() => assistant.sendMessage(context?.keyword
        ? `I searched for "${context.keyword}". Which of these results would you recommend, and why?`
        : 'Which of these results would you recommend, and why?'));
});
```

Write the question as a sentence. The assistant's safety filter removes what looks like personal data, and it took the short "Help me choose: breaker" for a username and blocked the message. With widget 1.2.0 a blocked message shows no answer and no error.

### Let the assistant open a search

A custom tool is a function the assistant can call. On a server-rendered site, showing results means opening the search page. Wait until the reply is complete: leaving the page earlier cuts the reply off.

```js
let pendingSearch = null;
window.addEventListener('hawkai-assistant:response-complete', () => {
    if (pendingSearch) location.href = pendingSearch;
});

assistant.initialize({
    // …
    tools: [
        {
            name: 'show_results_on_page',
            description:
                'Shows search results for a keyword on the page the visitor is looking at (it opens the search page). ' +
                'Use it when the visitor asks to see, list or browse products on the page.',
            inputSchema: {
                type: 'object',
                properties: { keyword: { type: 'string', description: 'What to search for, e.g. "20 amp breaker"' } },
                required: ['keyword'],
            },
            execute: async ({ keyword }) => {
                pendingSearch = '/search?q=' + encodeURIComponent(keyword);
                return `The search page with the results for "${keyword}" opens when you finish your reply.`;
            },
        },
    ],
});
```

The conversation is kept in the visitor's browser, so the chat stays open on the new page and the new page's context goes with the next question.

## Good to know

- **Start it once.** `initialize` works once per page and its settings are frozen afterwards.
- **Conversations are kept** in the visitor's browser (`localStorage`), so another page continues the same chat. The **+** button in the header starts a new one.
- **Tracking.** The widget tracks clicks on its own product cards for the assistant's engine, with its own visitor ID. Those clicks aren't joined to the searches your server tracks for the visitor.
- **No server calls needed.** The widget talks to the assistant service from the browser; nothing in this SDK is involved, and no API key is needed.
- **Instant Engage** goes well with the assistant: [Instant Engage](dotnet-sdk-instant-engage) fills the empty search box, and the assistant takes the longer questions.
