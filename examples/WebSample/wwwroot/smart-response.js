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
