# Smart Search

Smart Search adds three ways to search to the keyword search: **Concept search** finds items by meaning ("something to light a parking lot at night"), **Unified search** runs keyword and concept search together, and **Image search** (visual search) finds items that look like a picture, or like a description of one. Rapid UI has buttons for them. With `HawkSearch.Sdk` you set `RequestType` on the `SearchRequest`; everything else (facets, sorting, paging, tracking) works as for a keyword search.

> **Version 1.4.0 or later** of `HawkSearch.Sdk`.

The web sample in the [SDK repository](https://github.com/hawksearch/dotnet-sdk) has all three (B2B Demo engine): search for "something to light a parking lot at night" and click **Concept** (10 results instead of 2), or click the camera button next to the search box and drop a photo.

## Before you start

Each search type is turned on for your engine by HawkSearch: ask the HawkSearch CSD team (success@hawksearch.com, or the interest form in the Workbench) to activate the types you want. The setup of each is described in the [Concept Search](concept-search-implementation-guide), [Unified Search](unified-search-implementation-guide) and [Visual Search & Image Search](visual-search-image-search-implementation-guide) guides. Smart Search needs no API key: it is part of the search API, with the Client GUID.

## Concept and Unified search

```csharp
using HawkSearch.Sdk.Search;

var result = await hawk.Search.SearchAsync(new SearchRequest
{
    Keyword = "something to light a parking lot at night",
    RequestType = RequestTypes.ConceptSearch,   // or RequestTypes.UnifiedSearch
}, visitor);
```

| `RequestType` | Searches |
| --- | --- |
| `null` or `RequestTypes.DefaultSearch` | The keywords (the normal search). |
| `RequestTypes.ConceptSearch` | The meaning of the words. Best for questions and descriptions; product codes and exact names are better as keyword searches. |
| `RequestTypes.UnifiedSearch` | Keyword and concept search together. The [Unified Search guide](unified-search-implementation-guide) suggests keyword search for one or two words and Unified search for longer ones. |
| `RequestTypes.ImageSearch` | A picture (`ImageData`) or a description of one (`Keyword`). See below. |

Facets, `FacetSelections`, sorting and tracking work as usual. On the B2B Demo engine, Concept and Image search return about 10 of the best results on one page, whatever `MaxPerPage` says.

To let visitors choose, keep the type in the page address (the web sample uses `requestType=ConceptSearch`, the parameter Rapid UI uses) and add it to every link the page makes: facets, sorting, paging. The web sample shows "Search by Keyword · Concept · Unified" under the heading, and its header search box keeps a concept or unified type for the next search.

## Image search

An image search takes either a picture or a description of one:

```csharp
// By a description of the picture
var described = await hawk.Search.SearchAsync(new SearchRequest
{
    RequestType = RequestTypes.ImageSearch,
    Keyword = "cordless drill",
}, visitor);

// By the picture itself: JPEG, PNG or WebP, as a data URL ("data:image/jpeg;base64,…")
byte[] picture = File.ReadAllBytes("drill.jpg");
var byPicture = await hawk.Search.SearchAsync(new SearchRequest
{
    RequestType = RequestTypes.ImageSearch,
    ImageData = SearchRequest.ToImageData(picture, "image/jpeg"),
}, visitor);
```

`SearchRequest.ToImageData(bytes, contentType)` makes the data URL (base64). `SearchAsync` throws `ArgumentException` when `ImageData` is set without `RequestType = RequestTypes.ImageSearch`, because HawkSearch would ignore the picture and run an ordinary search. An image search with neither a picture nor a keyword returns everything.

### Keep pictures small

HawkSearch fails on pictures above about 3.5 MB of base64 (about 2.5 MB of file): an HTTP 500 "An error has occurred", or for larger ones a 400 that says the JSON is invalid. Photos from phones are often 3–10 MB. A picture redrawn at most 1024 pixels wide or high, as a JPEG, is 100–300 KB and finds the same items, so shrink pictures before searching:

- **On a website,** shrink the picture in the visitor's browser before it is uploaded (a canvas, as below). The upload is faster too.
- **On the server,** .NET has no built-in image resizing that works everywhere (`System.Drawing` is Windows-only). Use an image library such as ImageSharp or SkiaSharp, or refuse pictures over 2.5 MB with a clear message, as the web sample does when JavaScript is off.

## An image search page (web sample)

The web sample's image search works like this:

1. A camera button next to the search box opens a panel: drop or choose a picture, or describe one.
2. The browser shrinks the picture and posts it to `/image-search`.
3. The server keeps the picture under a short id and sends the browser to `/search?requestType=ImageSearch&img=<id>`.
4. The search page finds the picture by its id and searches with it. Facet, sorting and paging links keep `requestType` and `img`, so they search with the same picture, and so do reload and Back.

Keeping the picture on the server keeps the address short (a picture in the address would be hundreds of kilobytes) and avoids sending it again from the browser for every facet click.

### The panel

In the layout, next to the header search box. It works without JavaScript too (the form posts the original file); the script adds shrinking and drag and drop:

```html
<details class="image-search">
    <summary aria-label="Search by image" title="Search by image">
        <svg viewBox="0 0 24 24" width="22" height="22" aria-hidden="true"><path fill="none" stroke="currentColor" stroke-width="2" stroke-linejoin="round" d="M4 8h3l2-3h6l2 3h3v11H4z"/><circle cx="12" cy="13" r="3.5" fill="none" stroke="currentColor" stroke-width="2"/></svg>
    </summary>
    <div class="image-search__panel">
        <form class="image-upload" action="/image-search" method="post" enctype="multipart/form-data">
            <label class="image-drop">
                <input type="file" name="image" accept="image/jpeg,image/png,image/webp" required />
                <strong>Drop a picture here</strong> or <span class="image-pick">choose one</span>
                <small>JPEG, PNG or WebP. Finds items that look like it.</small>
            </label>
            <noscript><button type="submit">Search by image</button></noscript>
            <p class="image-error" role="alert" hidden></p>
        </form>
        <form class="image-describe" action="/search" method="get">
            <input type="hidden" name="requestType" value="ImageSearch" />
            <input type="search" name="q" required placeholder="Or describe a picture" aria-label="Describe a picture" />
            <button type="submit">Search</button>
        </form>
    </div>
</details>
```

### Shrinking the picture in the browser

`wwwroot/image-search.js`:

```javascript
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
```

### Keeping the picture on the server

`ImageStore.cs`, registered with `builder.Services.AddSingleton<ImageStore>();`:

```csharp
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Caching.Memory;

namespace WebSample;

/// <summary>
/// Image search: keeps uploaded pictures on the server under a short id, so the search page address stays short
/// (/search?requestType=ImageSearch&amp;img=3f9a0c…) and facets, paging, reload and Back keep the image search.
/// Pictures are kept for an hour after their last use. On more than one server, use a shared cache instead
/// (IDistributedCache, e.g. Redis).
/// </summary>
public class ImageStore
{
    private readonly MemoryCache cache = new(new MemoryCacheOptions { SizeLimit = 200_000_000 }); // ~200 MB of pictures at most

    /// <summary>Keeps an image (a data URL, as HawkSearch takes it) and returns its id.</summary>
    public string Add(string imageData)
    {
        var id = Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(imageData)))[..12].ToLowerInvariant();
        cache.Set(id, imageData, new MemoryCacheEntryOptions { SlidingExpiration = TimeSpan.FromHours(1), Size = imageData.Length });
        return id;
    }

    /// <summary>The image as a data URL, or null when the id is unknown or the picture has expired.</summary>
    public string? Get(string? id) => !string.IsNullOrEmpty(id) && cache.TryGetValue(id, out string? imageData) ? imageData : null;
}
```

The endpoints in `Program.cs`:

```csharp
// Image search: the picture from the "Search by image" form. wwwroot/image-search.js shrinks it in the browser first
// (1024 px JPEG, about 100–300 KB): HawkSearch fails on images above about 3.5 MB of base64. The picture is kept under a
// short id and the visitor goes on to /search?requestType=ImageSearch&img=<id>. Without JavaScript the form posts the
// original file, so only smaller pictures work.
app.MapPost("/image-search", async (HttpRequest request, ImageStore images, CancellationToken ct) =>
{
    var fromScript = request.Headers.Accept.ToString().Contains("application/json");
    IResult Fail(string message) => fromScript ? Results.Json(new { error = message }, statusCode: 400) : Results.Text(message, statusCode: 400);

    if (!request.HasFormContentType) return Fail("Choose a picture.");
    var file = (await request.ReadFormAsync(ct)).Files["image"];
    if (file == null || file.Length == 0) return Fail("Choose a picture.");
    if (file.ContentType is not ("image/jpeg" or "image/png" or "image/webp")) return Fail("Use a JPEG, PNG or WebP picture.");
    if (file.Length > 2_500_000) return Fail("That picture is too large (over 2.5 MB). With JavaScript on, the page shrinks it before sending it.");

    using var bytes = new MemoryStream();
    await file.CopyToAsync(bytes, ct);
    var id = images.Add(SearchRequest.ToImageData(bytes.ToArray(), file.ContentType));
    var url = "/search?requestType=ImageSearch&img=" + id;
    return fromScript ? Results.Json(new { url }) : Results.Redirect(url);
});

// The uploaded picture, shown on the search page above its results.
app.MapGet("/image-search/{id}", (string id, ImageStore images) =>
{
    var data = images.Get(id);
    if (data == null) return Results.NotFound();
    var comma = data.IndexOf(',');
    var type = data[5..data.IndexOf(';')]; // "data:image/jpeg;base64,…"
    return Results.File(Convert.FromBase64String(data[(comma + 1)..]), type);
});
```

### The search page

In the page model, before the search (`RequestType` and `ImageId` are bound from the `requestType` and `img` address parameters):

```csharp
// Smart Search: only the known types; DefaultSearch is the same as none. Landing pages are plain searches.
RequestType = IsLanding ? null : new[] { RequestTypes.ConceptSearch, RequestTypes.UnifiedSearch, RequestTypes.ImageSearch }
    .FirstOrDefault(t => string.Equals(t, RequestType, StringComparison.OrdinalIgnoreCase));
string? imageData = null;
if (IsImageSearch && !string.IsNullOrEmpty(ImageId))
{
    imageData = images.Get(ImageId);
    HasImage = imageData != null;
    ImageExpired = !HasImage;
    if (HasImage) Keyword = null; // the picture is the search
    else ImageId = null;
}
// An image search needs a picture or a description: without either, show everything
if (IsImageSearch && !HasImage && string.IsNullOrWhiteSpace(Keyword)) RequestType = null;

var request = new SearchRequest
{
    Keyword = IsLanding ? null : Keyword ?? "",
    RequestType = RequestType,
    ImageData = imageData,
```

The rest of the page is the normal search page: see [Searching operations](dotnet-sdk-searching-operations). When the picture has expired, the sample says so and asks the visitor to upload it again.

## Without the SDK

The same request in plain JSON, for any language: `POST https://<engine>.searchapi-na.hawksearch.com/api/v2/search` with

```json
{
  "ClientGuid": "<your client GUID>",
  "RequestType": "ImageSearch",
  "ImageData": "data:image/jpeg;base64,/9j/4AAQSkZJRgABAQ…"
}
```

`RequestType` is `ConceptSearch` or `UnifiedSearch` with a `Keyword` for the other types. See [Search API v2](https://developerdocs.hawksearch.com/reference/searchv2_search-1).
