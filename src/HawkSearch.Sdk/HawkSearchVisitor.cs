using System;

namespace HawkSearch.Sdk
{
    /// <summary>
    /// The site visitor a call is made for. HawkSearch requires the visitor's IP address (sent as X-Forwarded-For)
    /// and browser User-Agent on search, autocomplete, recommendation and tracking calls made from a server, so it
    /// can tell people from bots. The visitor and visit ids tie tracking events and personalisation together.
    /// </summary>
    public class HawkSearchVisitor
    {
        /// <summary>The visitor's IP address (IPv4 or IPv6). Behind a proxy, the leftmost address the trusted proxy forwarded.</summary>
        public string? IpAddress { get; set; }

        /// <summary>The visitor's browser User-Agent, as received.</summary>
        public string? UserAgent { get; set; }

        /// <summary>Long-lived id for this browser (keep it in a cookie for about a year).</summary>
        public Guid? VisitorId { get; set; }

        /// <summary>Id for this visit (keep it in a cookie for a few hours).</summary>
        public Guid? VisitId { get; set; }

        /// <summary>A new visitor with fresh visitor and visit ids.</summary>
        public static HawkSearchVisitor CreateNew(string? ipAddress = null, string? userAgent = null) => new HawkSearchVisitor
        {
            IpAddress = ipAddress,
            UserAgent = userAgent,
            VisitorId = Guid.NewGuid(),
            VisitId = Guid.NewGuid(),
        };
    }
}
