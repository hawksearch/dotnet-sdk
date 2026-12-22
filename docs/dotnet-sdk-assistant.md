# Assistant

The HawkSearch Assistant is the AI chat in the bottom-right corner of the page: it answers questions, searches your index and shows products. It's a browser widget, [`@bridgeline-digital/hawkai-assistant`](https://www.npmjs.com/package/@bridgeline-digital/hawkai-assistant), so it isn't part of this SDK: your pages load it with a script tag. This page shows how to add it to an ASP.NET site and make it match your design.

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

## Going further

The widget can do more than the default chat: `setContext` sends facts about the page with every question (the product the visitor is looking at, for example), `sendMessage` opens the chat with a question, and custom tools let the assistant call your own code. They're described in [Embedding Your Assistant](https://developerdocs.hawksearch.com/docs/embedding-your-assistant). Write the page's facts into the page from Razor as JSON, the same way as the IDs above. If you write a question for the visitor, write it as a sentence: the assistant's safety filter took the short "Help me choose: breaker" for a username and blocked it, and widget 1.2.0 shows nothing for a blocked message.

## Good to know

- **Start it once.** `initialize` works once per page and its settings are frozen afterwards.
- **Conversations are kept** in the visitor's browser (`localStorage`), so another page continues the same chat. The **+** button in the header starts a new one.
- **Tracking.** The widget tracks clicks on its own product cards for the assistant's engine, with its own visitor ID. Those clicks aren't joined to the searches your server tracks for the visitor.
- **No server calls needed.** The widget talks to the assistant service from the browser; nothing in this SDK is involved, and no API key is needed.
- **Instant Engage** goes well with the assistant: [Instant Engage](dotnet-sdk-instant-engage) fills the empty search box, and the assistant takes the longer questions.
