// The HawkSearch Assistant (AI chat widget, @bridgeline-digital/hawkai-assistant) on every page of the sample.
// The layout renders the IDs (#assistant-config) and loads the widget's script; the search page renders what the
// visitor is looking at (#assistant-context). Add ?look=dashboard to an address to see the look set in the dashboard.
(() => {
    const assistant = window.HawkAI?.Assistant;
    const configTag = document.getElementById('assistant-config');
    if (!assistant || !configTag) return;
    const read = (id) => { const tag = document.getElementById(id); return tag ? JSON.parse(tag.textContent) : null; };

    // This site's look. Settings under ui win over the dashboard's; ui.styles is CSS inside the widget.
    const siteLook = {
        heading: 'Product assistant',
        logoUrl: '/img/hawksearchiconwhite.png',
        theme: 'light',
        colors: { primary: { default: '#f96d30', hover: '#f75318' } },
        styles: `
            :host, button, input, textarea { font-family: Urbanist, system-ui, sans-serif; }
            .hawkai-assistant__window:not(.hawkai-assistant__window--fullscreen) { border-radius: 24px; overflow: hidden; box-shadow: 0 18px 50px rgba(0, 0, 67, .22); }
            .hawkai-assistant__window__header { background: #000043; color: #fff; }
            .hawkai-assistant__window__title { color: #fff; font-weight: 700; font-size: 18px; }
            .hawkai-assistant__window__header-button { color: #fff; }
            .hawkai-assistant__trigger { background: #000043; color: #fff; }
            .hawkai-assistant__message__bubble--assistant { background: #f3f1fd; border-radius: 18px; }
            .hawkai-assistant__message__bubble--user { background: #000043; color: #fff; border-radius: 18px; }
            .hawkai-assistant__prompt-options__button { border-radius: 999px; }
            .hawkai-assistant__form__text-input { border-radius: 16px; }
            .hawkai-assistant__form__send-button { border-radius: 999px; color: #fff; }
            .hawkai-assistant__product { border-radius: 16px; }
        `,
    };
    const useSiteLook = new URLSearchParams(location.search).get('look') !== 'dashboard';

    // A search the assistant asked for: the page is server-rendered, so it opens once the reply is complete
    // (leaving the page earlier would cut the reply off). The conversation continues on the new page.
    let pendingSearch = null;
    window.addEventListener('hawkai-assistant:response-complete', () => {
        if (pendingSearch) location.href = pendingSearch;
    });

    const ready = assistant.initialize({
        ...read('assistant-config'),
        ui: {
            ...(useSiteLook ? siteLook : {}),
            // Which of the engine's fields the product cards in the chat read
            hawkSearchFieldMappings: { title: 'name', imageUrl: 'imageurl', brand: 'manufacturer_name' },
        },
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

    // Tell the assistant what the visitor is looking at (search and landing pages)
    const context = read('assistant-context');
    ready.then(() => assistant.setContext(context ?? { page: document.title }));

    // "Ask the assistant" on the search page: hand the search over, written as a sentence
    const ask = document.querySelector('[data-ask-assistant]');
    if (ask) {
        ask.hidden = false;
        ask.addEventListener('click', () => {
            ready.then(() => assistant.sendMessage(context?.keyword
                ? `I searched for "${context.keyword}". Which of these results would you recommend, and why?`
                : 'Which of these results would you recommend, and why?'));
        });
    }
})();
