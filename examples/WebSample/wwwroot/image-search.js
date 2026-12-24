// Image search: shrinks the picture in the browser, sends it to /image-search, then opens the search page it returns.
// HawkSearch fails on images above about 3.5 MB of base64, and phone photos are often bigger, so every picture is
// redrawn at most 1024 pixels wide or high as a JPEG (about 100–300 KB) before it is sent.
(() => {
    const form = document.querySelector('.image-upload');
    if (!form) return;
    const input = form.querySelector('input[type=file]');
    const drop = form.querySelector('.image-drop');
    const error = form.querySelector('.image-error');

    // The picture as a JPEG Blob, at most maxSize pixels on its longest side (photos keep their orientation).
    async function shrink(file, maxSize = 1024, quality = 0.85) {
        let picture;
        try {
            picture = await createImageBitmap(file, { imageOrientation: 'from-image' });
        } catch {
            picture = await new Promise((resolve, reject) => {
                const img = new Image();
                img.onload = () => resolve(img);
                img.onerror = () => reject(new Error('That file is not a picture this browser can read.'));
                img.src = URL.createObjectURL(file);
            });
        }
        const scale = Math.min(1, maxSize / Math.max(picture.width, picture.height));
        const canvas = document.createElement('canvas');
        canvas.width = Math.round(picture.width * scale);
        canvas.height = Math.round(picture.height * scale);
        const ctx = canvas.getContext('2d');
        ctx.fillStyle = '#fff'; // transparent PNGs get a white background, not black
        ctx.fillRect(0, 0, canvas.width, canvas.height);
        ctx.drawImage(picture, 0, 0, canvas.width, canvas.height);
        return new Promise((resolve, reject) =>
            canvas.toBlob((blob) => (blob ? resolve(blob) : reject(new Error('The picture could not be read.'))), 'image/jpeg', quality));
    }

    function showError(message) {
        error.textContent = message;
        error.hidden = !message;
    }

    async function search(file) {
        showError('');
        form.classList.add('is-busy');
        try {
            const body = new FormData();
            body.append('image', await shrink(file), 'picture.jpg');
            const response = await fetch(form.action, { method: 'POST', body, headers: { Accept: 'application/json' } });
            const answer = await response.json();
            if (!response.ok) throw new Error(answer.error);
            location.href = answer.url;
        } catch (e) {
            showError(e.message || 'That picture could not be used.');
            form.classList.remove('is-busy');
        }
    }

    input.addEventListener('change', () => input.files[0] && search(input.files[0]));
    form.addEventListener('submit', (e) => {
        e.preventDefault();
        if (input.files[0]) search(input.files[0]);
    });
    drop.addEventListener('dragover', (e) => { e.preventDefault(); drop.classList.add('is-over'); });
    drop.addEventListener('dragleave', () => drop.classList.remove('is-over'));
    drop.addEventListener('drop', (e) => {
        e.preventDefault();
        drop.classList.remove('is-over');
        const file = e.dataTransfer.files[0];
        if (file) search(file);
    });
    // Close the panel on Escape or a click elsewhere
    const panel = form.closest('details');
    document.addEventListener('keydown', (e) => { if (e.key === 'Escape') panel.open = false; });
    document.addEventListener('click', (e) => { if (!panel.contains(e.target)) panel.open = false; });
})();
