using System.Net;
using System.Text;

namespace HawkSearch.Sdk.Tests;

/// <summary>Records requests and answers with canned responses: nothing reaches HawkSearch.</summary>
public sealed class FakeHandler : HttpMessageHandler
{
    public List<(HttpRequestMessage Request, string Body)> Requests { get; } = new();
    private readonly Func<HttpRequestMessage, HttpResponseMessage> respond;

    public FakeHandler(string json = "{}", HttpStatusCode status = HttpStatusCode.OK)
        : this(_ => new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") }) { }

    public FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) => this.respond = respond;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content == null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add((request, body));
        return respond(request);
    }

    public static string Sample(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Samples", name));

    public static HawkSearchClient Client(FakeHandler handler, Action<HawkSearchOptions>? configure = null)
    {
        var options = new HawkSearchOptions { Engine = "demoengine", ClientGuid = "00000000000000000000000000000abc" };
        configure?.Invoke(options);
        return new HawkSearchClient(options, new HttpClient(handler));
    }

    public static string Header(HttpRequestMessage r, string name)
        => r.Headers.NonValidated.TryGetValues(name, out var v) ? v.ToString() : r.Content?.Headers.NonValidated.TryGetValues(name, out var c) == true ? c.ToString() : "";
}
