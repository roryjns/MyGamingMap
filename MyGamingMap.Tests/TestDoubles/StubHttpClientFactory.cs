using System.Collections.Concurrent;

namespace MyGamingMap.Tests.TestDoubles;

internal sealed record HttpRequestSnapshot(
    HttpMethod Method,
    Uri RequestUri,
    string? Content,
    string? AuthorizationScheme,
    string? AuthorizationParameter);

internal sealed class StubHttpClientFactory : IHttpClientFactory, IDisposable
{
    private readonly Func<HttpRequestSnapshot, CancellationToken, Task<HttpResponseMessage>> _responder;
    private readonly Uri _baseAddress;
    private readonly ConcurrentBag<HttpClient> _clients = new();
    private readonly ConcurrentQueue<HttpRequestSnapshot> _requests = new();
    private readonly ConcurrentQueue<string> _clientNames = new();

    public StubHttpClientFactory(
        Func<HttpRequestSnapshot, CancellationToken, Task<HttpResponseMessage>> responder,
        string baseAddress = "https://m.np.playstation.com/api/")
    {
        _responder = responder ?? throw new ArgumentNullException(nameof(responder));
        _baseAddress = new Uri(baseAddress, UriKind.Absolute);
    }

    public IReadOnlyList<HttpRequestSnapshot> Requests => _requests.ToArray();

    public IReadOnlyList<string> ClientNames => _clientNames.ToArray();

    public HttpClient CreateClient(string name)
    {
        _clientNames.Enqueue(name);
        var handler = new CallbackHttpMessageHandler(SendAsync);
        var client = new HttpClient(handler)
        {
            BaseAddress = _baseAddress,
            Timeout = TimeSpan.FromSeconds(30)
        };

        _clients.Add(client);
        return client;
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var body = request.Content is null
            ? null
            : await request.Content.ReadAsStringAsync(cancellationToken);

        var snapshot = new HttpRequestSnapshot(
            request.Method,
            request.RequestUri ?? throw new InvalidOperationException("The request URI was not set."),
            body,
            request.Headers.Authorization?.Scheme,
            request.Headers.Authorization?.Parameter);

        _requests.Enqueue(snapshot);
        return await _responder(snapshot, cancellationToken);
    }

    public void Dispose()
    {
        foreach (var client in _clients)
        {
            client.Dispose();
        }
    }

    private sealed class CallbackHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) => send(request, cancellationToken);
    }
}
