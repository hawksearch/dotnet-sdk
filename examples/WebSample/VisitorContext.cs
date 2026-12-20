using HawkSearch.Sdk;
using HawkSearch.Sdk.Tracking;

namespace WebSample;

/// <summary>
/// The current visitor for HawkSearch: IP address and User-Agent from the request (HawkSearch requires both on
/// server-side calls), visitor and visit ids from first-party cookies (created when missing).
/// </summary>
public sealed class VisitorContext
{
    public const string VisitorCookie = "hawk_visitor_id"; // about a year
    public const string VisitCookie = "hawk_visit_id";     // 4 hours, renewed on every request
    public const string QueryCookie = "hawk_query_id";     // one keyword's searches (tracking QueryId)

    private readonly HttpContext http;

    public VisitorContext(IHttpContextAccessor accessor)
    {
        http = accessor.HttpContext ?? throw new InvalidOperationException("No HTTP request.");
        Visitor = new HawkSearchVisitor
        {
            IpAddress = http.Connection.RemoteIpAddress?.ToString(), // the real client IP after UseForwardedHeaders
            UserAgent = http.Request.Headers.UserAgent.ToString(),
            VisitorId = Id(VisitorCookie, TimeSpan.FromDays(360)),
            VisitId = Id(VisitCookie, TimeSpan.FromHours(4)),
        };
    }

    public HawkSearchVisitor Visitor { get; }

    /// <summary>The page, for tracking events.</summary>
    public PageInfo Page => new() { RequestPath = http.Request.Path, QueryString = http.Request.QueryString.Value?.TrimStart('?') };

    /// <summary>The QueryId for search tracking: a new one for a new search, the same one for refinements.</summary>
    public Guid QueryId(bool newSearch)
    {
        if (!newSearch && Guid.TryParse(http.Request.Cookies[QueryCookie], out var existing)) return existing;
        var id = Guid.NewGuid();
        http.Response.Cookies.Append(QueryCookie, id.ToString(), Options(null));
        return id;
    }

    private Guid Id(string cookie, TimeSpan lifetime)
    {
        if (!Guid.TryParse(http.Request.Cookies[cookie], out var id)) id = Guid.NewGuid();
        http.Response.Cookies.Append(cookie, id.ToString(), Options(lifetime));
        return id;
    }

    private CookieOptions Options(TimeSpan? lifetime) => new()
    {
        HttpOnly = true,
        IsEssential = true,
        SameSite = SameSiteMode.Lax,
        Secure = http.Request.IsHttps,
        Expires = lifetime == null ? null : DateTimeOffset.UtcNow.Add(lifetime.Value),
    };
}

/// <summary>Only redirect to the store's own hosts (stops the click endpoints being used as open redirects).</summary>
public sealed class LinkGuard
{
    private readonly HashSet<string> hosts;

    public LinkGuard(IConfiguration config)
        => hosts = new HashSet<string>(config.GetSection("Sample:LinkHosts").Get<string[]>() ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);

    public bool IsAllowed(string? url)
        => Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp) && hosts.Contains(u.Host);
}
