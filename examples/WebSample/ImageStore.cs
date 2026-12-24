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
