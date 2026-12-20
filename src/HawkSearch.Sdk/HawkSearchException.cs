using System;
using System.Net;

namespace HawkSearch.Sdk
{
    /// <summary>A HawkSearch API call failed: the service answered with an error status, or an answer could not be read.</summary>
    public class HawkSearchException : Exception
    {
        /// <summary>The HTTP status HawkSearch answered with (null when the answer could not be read).</summary>
        public HttpStatusCode? StatusCode { get; }

        /// <summary>The start of HawkSearch's answer (up to 2,000 characters), for logging.</summary>
        public string? ResponseBody { get; }

        /// <summary>The address that was called.</summary>
        public Uri? RequestUri { get; }

        /// <summary>Creates the exception.</summary>
        public HawkSearchException(string message, HttpStatusCode? statusCode = null, string? responseBody = null, Uri? requestUri = null, Exception? inner = null)
            : base(message, inner)
        {
            StatusCode = statusCode;
            ResponseBody = responseBody;
            RequestUri = requestUri;
        }
    }
}
