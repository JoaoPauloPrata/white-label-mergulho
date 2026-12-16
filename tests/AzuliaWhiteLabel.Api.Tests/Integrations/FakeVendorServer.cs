using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;

namespace AzuliaWhiteLabel.Api.Tests.Integrations;

/// <summary>
/// A vendor API in memory: routes by method and path (query string apart), records every request. No real vendor is
/// ever called by the tests.
/// </summary>
internal sealed class FakeVendorServer : HttpMessageHandler, IHttpClientFactory
{
    private readonly List<(string Method, string Path, Func<HttpRequestMessage, HttpResponseMessage> Answer)> _routes = [];

    public ConcurrentQueue<HttpRequestMessage> Requests { get; } = new();

    public FakeVendorServer On(string method, string path, Func<HttpRequestMessage, HttpResponseMessage> answer)
    {
        _routes.Insert(0, (method, path, answer));
        return this;
    }

    public FakeVendorServer Get(string path, object body) => On("GET", path, _ => Json(body));

    public static HttpResponseMessage Json(object body, HttpStatusCode status = HttpStatusCode.OK) => new(status)
    {
        Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json")
    };

    public static HttpResponseMessage Status(HttpStatusCode status) => new(status) { Content = new StringContent("{\"secret\":\"echo\"}") };

    public static string Query(HttpRequestMessage request, string name)
        => System.Web.HttpUtility.ParseQueryString(request.RequestUri!.Query)[name] ?? "";

    public IEnumerable<HttpRequestMessage> To(string path) => Requests.Where(r => r.RequestUri!.AbsolutePath == path);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Enqueue(request);
        var route = _routes.FirstOrDefault(r => r.Method == request.Method.Method && r.Path == request.RequestUri!.AbsolutePath);
        return Task.FromResult(route.Answer is null ? Status(HttpStatusCode.NotFound) : route.Answer(request));
    }

    public HttpClient CreateClient(string name) => new(this, disposeHandler: false);
}
