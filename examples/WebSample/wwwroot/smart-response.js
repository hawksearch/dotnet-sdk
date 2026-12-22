// Smart Response on the search page: shows the answer from /api/smart-response (Program.cs) as it's written.
(() => {
    const box = document.getElementById('smart-response');
    if (!box) return;
    const body = box.querySelector('.smart-response__body');
    const list = box.querySelector('.smart-response__items');
    let answer = '';
    box.hidden = false;

    const source = new EventSource('/api/smart-response?q=' + encodeURIComponent(box.dataset.q));
    // Close on the last event, and on any error: an EventSource would otherwise connect again and again
    const stop = () => {
        source.close();
        if (!answer) box.hidden = true; // nothing to say (or it failed): the results are still there
    };
    source.addEventListener('text', (e) => {
        answer += JSON.parse(e.data).delta;
        // Paragraphs, with the agent's **bold** words in bold. Text only: the answer is never used as HTML.
        body.replaceChildren(...answer.split(/\n{2,}/).map((paragraph) => {
            const p = document.createElement('p');
            paragraph.split(/\*\*(.+?)\*\*/g).forEach((part, i) => p.append(i % 2 ? Object.assign(document.createElement('strong'), { textContent: part }) : part));
            return p;
        }));
    });
    source.addEventListener('results', (e) => {
        for (const item of JSON.parse(e.data)) {
            const a = Object.assign(document.createElement('a'), { href: item.href || '#', title: item.reason || '' });
            if (item.image) a.append(Object.assign(document.createElement('img'), { src: item.image, alt: '' }));
            a.append(Object.assign(document.createElement('span'), { textContent: item.title }));
            if (item.price) a.append(Object.assign(document.createElement('b'), { textContent: '$' + item.price }));
            const li = document.createElement('li');
            li.append(a);
            list.append(li);
        }
    });
    source.addEventListener('done', stop);
    source.addEventListener('failed', stop);
    source.onerror = stop;
})();
