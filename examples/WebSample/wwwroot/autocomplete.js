// Autocomplete for the search box: asks this site's /api/autocomplete (which calls HawkSearch on the server) and
// shows products, categories and popular searches. Links go through /go/ac so the click is tracked.
(() => {
    const input = document.querySelector('input[data-autocomplete]');
    if (!input) return;
    const box = input.form.querySelector('.ac');
    let timer, controller, active = -1;
    const esc = (s) => String(s ?? '').replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c]);

    const close = () => { box.hidden = true; box.innerHTML = ''; active = -1; };
    const links = () => [...box.querySelectorAll('a')];

    // q = '' asks for Instant Engage (what's trending, before the visitor types)
    async function load(q) {
        controller?.abort();
        controller = new AbortController();
        try {
            const r = await fetch(`${input.dataset.autocomplete}?q=${encodeURIComponent(q)}`, { signal: controller.signal });
            const d = await r.json();
            let html = '';
            if (d.products.length) html += `<h4>${esc(d.productHeading || 'Products')}</h4>` + d.products.map((p) => `<a href="${esc(p.href)}">${p.image ? `<img src="${esc(p.image)}" alt="">` : ''}<span>${esc(p.title)}</span></a>`).join('');
            if (d.categories.length) html += `<h4>${esc(d.categoryHeading || 'Categories')}</h4>` + d.categories.map((c) => `<a href="${esc(c.href)}">${esc(c.title)}</a>`).join('');
            if (d.popular.length) html += `<h4>${esc(d.popularHeading || 'Popular searches')}</h4><div>` + d.popular.map((p) => `<a class="pop" href="${esc(p.href)}">${esc(p.title)}</a>`).join('') + '</div>';
            if (!html || input.value.trim() !== q) return close();
            box.innerHTML = html;
            box.hidden = false;
            active = -1;
        } catch (e) {
            if (e.name !== 'AbortError') close();
        }
    }

    input.addEventListener('input', () => {
        clearTimeout(timer);
        const q = input.value.trim();
        if (q.length === 0) return load('');
        if (q.length < 2) return close();
        timer = setTimeout(() => load(q), 180);
    });
    // Instant Engage: clicking into the empty box shows what's trending
    input.addEventListener('focus', () => { if (!input.value.trim() && box.hidden) load(''); });
    input.addEventListener('keydown', (e) => {
        const items = links();
        if (box.hidden || !items.length) return;
        if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
            e.preventDefault();
            active = (active + (e.key === 'ArrowDown' ? 1 : -1) + items.length) % items.length;
            items.forEach((a, i) => a.classList.toggle('active', i === active));
        } else if (e.key === 'Enter' && active >= 0) {
            e.preventDefault();
            location.href = items[active].href;
        } else if (e.key === 'Escape') {
            close();
        }
    });
    document.addEventListener('click', (e) => { if (!input.form.contains(e.target)) close(); });
})();
