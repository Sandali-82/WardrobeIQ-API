using System.Net;
using System.Text;

namespace WardrobeApi.Tests.TestHelpers;

// Stands in for the network so HttpClient-based services can be tested
// without calling the real API. Responses are queued and returned in order;
// every request is recorded so tests can inspect what was sent.
public class FakeHttpMessageHandler : HttpMessageHandler
{
    private readonly Queue<Func<CancellationToken, Task<HttpResponseMessage>>> _queued = new();
    private Func<CancellationToken, Task<HttpResponseMessage>>? _default;

    public List<string> RequestUrls { get; } = new();
    public List<string> RequestBodies { get; } = new();
    public List<string?> ApiKeyHeaders { get; } = new();

    public FakeHttpMessageHandler Respond(HttpStatusCode status, string body)
    {
        _queued.Enqueue(_ => Task.FromResult(Build(status, body)));
        return this;
    }

    // Used for every request once the queue is empty.
    public FakeHttpMessageHandler RespondAlways(HttpStatusCode status, string body)
    {
        _default = _ => Task.FromResult(Build(status, body));
        return this;
    }

    public FakeHttpMessageHandler Throw(Exception exception)
    {
        _queued.Enqueue(_ => throw exception);
        return this;
    }

    // Never answers; only ends when the caller cancels (simulates a slow server).
    public FakeHttpMessageHandler Hang()
    {
        _queued.Enqueue(async ct =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return Build(HttpStatusCode.OK, "{}");
        });
        return this;
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        RequestUrls.Add(request.RequestUri!.ToString());
        RequestBodies.Add(request.Content == null
            ? ""
            : await request.Content.ReadAsStringAsync(cancellationToken));
        ApiKeyHeaders.Add(request.Headers.TryGetValues("x-goog-api-key", out var values)
            ? values.Single()
            : null);

        if (_queued.Count > 0)
            return await _queued.Dequeue()(cancellationToken);

        if (_default != null)
            return await _default(cancellationToken);

        throw new InvalidOperationException(
            $"No response was queued for request number {RequestUrls.Count}.");
    }

    private static HttpResponseMessage Build(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
}
