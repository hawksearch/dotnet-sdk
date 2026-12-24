using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace HawkSearch.Sdk.Internal
{
    /// <summary>Sends JSON to HawkSearch with the required headers and reads the answer.</summary>
    internal sealed class Transport
    {
        internal static readonly string SdkVersion =
            typeof(Transport).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion?.Split('+')[0] ?? "1.4.0";

        internal static readonly JsonSerializerOptions Json = new JsonSerializerOptions
        {
            PropertyNamingPolicy = null,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            PropertyNameCaseInsensitive = true,
            NumberHandling = JsonNumberHandling.AllowReadingFromString,
        };

        private readonly HttpClient http;
        private readonly HawkSearchOptions options;

        public Transport(HttpClient http, HawkSearchOptions options)
        {
            this.http = http;
            this.options = options;
        }

        public HawkSearchOptions Options => options;

        /// <summary>The User-Agent for calls without a visitor: "MyApp/1.0 HawkSearch.Sdk/1.0.0 (.NET)".</summary>
        internal string ServerUserAgent =>
            (string.IsNullOrWhiteSpace(options.ApplicationName) ? "" : options.ApplicationName!.Trim() + " ") + $"HawkSearch.Sdk/{SdkVersion} (.NET)";

        public Task<T> PostAsync<T>(string service, string path, object body, HawkSearchVisitor? visitor, bool apiKey, CancellationToken ct, TimeSpan? timeout = null)
            => SendAsync<T>(HttpMethod.Post, service, path, body, visitor, apiKey, ct, timeout);

        public Task<T> GetAsync<T>(string service, string path, bool apiKey, CancellationToken ct)
            => SendAsync<T>(HttpMethod.Get, service, path, null, null, apiKey, ct, null);

        public async Task<T> SendAsync<T>(HttpMethod method, string service, string path, object? body, HawkSearchVisitor? visitor, bool apiKey, CancellationToken ct, TimeSpan? timeout)
        {
            var uri = new Uri(options.HostFor(service), path);
            using var request = new HttpRequestMessage(method, uri);
            request.Headers.TryAddWithoutValidation("X-HawkSearch-ClientGuid", options.ClientGuid);
            var ua = string.IsNullOrWhiteSpace(visitor?.UserAgent) ? ServerUserAgent : visitor!.UserAgent!;
            request.Headers.TryAddWithoutValidation("User-Agent", ua);
            if (!string.IsNullOrWhiteSpace(visitor?.IpAddress)) request.Headers.TryAddWithoutValidation("X-Forwarded-For", visitor!.IpAddress!.Trim());
            if (apiKey)
            {
                if (string.IsNullOrWhiteSpace(options.ApiKey))
                    throw new InvalidOperationException("This call needs HawkSearchOptions.ApiKey (indexing and fields only; keep the key on your server).");
                request.Headers.TryAddWithoutValidation("X-HawkSearch-ApiKey", options.ApiKey);
            }
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            if (body != null)
            {
                var json = body is string s ? s : JsonSerializer.Serialize(body, body.GetType(), Json);
                request.Content = new StringContent(json, Encoding.UTF8, "application/json");
            }

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(timeout ?? options.Timeout);
            HttpResponseMessage response;
            try
            {
                response = await http.SendAsync(request, HttpCompletionOption.ResponseContentRead, cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                throw new HawkSearchException($"HawkSearch did not answer within {(timeout ?? options.Timeout).TotalSeconds:0} seconds.", requestUri: uri);
            }
            catch (HttpRequestException e)
            {
                throw new HawkSearchException($"Could not reach HawkSearch at {uri.Host}: {e.Message}", requestUri: uri, inner: e);
            }

            using (response)
            {
                var text = response.Content == null ? "" : await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                    throw new HawkSearchException($"HawkSearch answered {(int)response.StatusCode} {response.ReasonPhrase} for {method} {uri.AbsolutePath}.", response.StatusCode, Clip(text), uri);
                if (typeof(T) == typeof(string)) return (T)(object)text;
                if (string.IsNullOrWhiteSpace(text)) return default!;
                try
                {
                    return JsonSerializer.Deserialize<T>(text, Json)!;
                }
                catch (JsonException e)
                {
                    throw new HawkSearchException($"Could not read HawkSearch's answer from {uri.AbsolutePath}: {e.Message}", response.StatusCode, Clip(text), uri, e);
                }
            }
        }

        /// <summary>POSTs JSON to a full address outside the engine's hosts (the assistant service) and reads the JSON answer.</summary>
        public async Task<T> PostToAsync<T>(Uri uri, object body, CancellationToken ct)
        {
            using var response = await PostRawAsync(uri, body, "application/json", HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);
            var text = response.Content == null ? "" : await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(text)) return default!;
            try
            {
                return JsonSerializer.Deserialize<T>(text, Json)!;
            }
            catch (JsonException e)
            {
                throw new HawkSearchException($"Could not read the answer from {uri.Host}: {e.Message}", response.StatusCode, Clip(text), uri, e);
            }
        }

        /// <summary>
        /// POSTs JSON to a full address and returns as soon as the answer starts (server-sent events). The timeout
        /// covers the wait for the first byte; reading the stream is limited by the caller's cancellation token.
        /// </summary>
        public Task<HttpResponseMessage> PostStreamAsync(Uri uri, object body, CancellationToken ct)
            => PostRawAsync(uri, body, "text/event-stream", HttpCompletionOption.ResponseHeadersRead, ct);

        private async Task<HttpResponseMessage> PostRawAsync(Uri uri, object body, string accept, HttpCompletionOption completion, CancellationToken ct)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, uri);
            request.Headers.TryAddWithoutValidation("User-Agent", ServerUserAgent);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(accept));
            request.Content = new StringContent(JsonSerializer.Serialize(body, body.GetType(), Json), Encoding.UTF8, "application/json");

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(options.Timeout);
            HttpResponseMessage response;
            try
            {
                response = await http.SendAsync(request, completion, cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                throw new HawkSearchException($"{uri.Host} did not answer within {options.Timeout.TotalSeconds:0} seconds.", requestUri: uri);
            }
            catch (HttpRequestException e)
            {
                throw new HawkSearchException($"Could not reach {uri.Host}: {e.Message}", requestUri: uri, inner: e);
            }
            if (!response.IsSuccessStatusCode)
            {
                using (response)
                {
                    var text = response.Content == null ? "" : await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    throw new HawkSearchException($"{uri.Host} answered {(int)response.StatusCode} {response.ReasonPhrase} for POST {uri.AbsolutePath}.", response.StatusCode, Clip(text), uri);
                }
            }
            return response;
        }

        private static string Clip(string text) => text.Length > 2000 ? text.Substring(0, 2000) : text;
    }
}
