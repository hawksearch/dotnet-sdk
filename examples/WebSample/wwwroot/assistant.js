// The HawkSearch Assistant (AI chat widget, @bridgeline-digital/hawkai-assistant) on every page of the sample.
// The layout renders the IDs (#assistant-config) and loads the widget's script. Add ?look=dashboard to an address to
// see the look set in the dashboard.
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

    assistant.initialize({
        ...read('assistant-config'),
        ui: {
            ...(useSiteLook ? siteLook : {}),
            // Which of the engine's fields the product cards in the chat read
            hawkSearchFieldMappings: { title: 'name', imageUrl: 'imageurl', brand: 'manufacturer_name' },
        },
    });
})();
