using System.Net;
using System.Net.Sockets;
using System.Text;

namespace UnitTest;

internal sealed record FakeRestRequest(String Method, String Path, String Query, String? Authorization, String Body, Int32 ClientPort);

internal sealed class FakeRestServer : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _loop;
    private readonly List<FakeRestRequest> _requests = [];
    private Exception? _error;

    public Int32 Port { get; }

    public String BaseUrl { get; }

    public Exception? Error => _error;

    public Func<FakeRestRequest, CancellationToken, Task<(Int32 Status, String Body)>> Handler { get; set; }

    public FakeRestServer(Func<FakeRestRequest, CancellationToken, Task<(Int32 Status, String Body)>> handler)
    {
        Handler = handler;

        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        Port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();

        BaseUrl = $"http://127.0.0.1:{Port}";
        _listener.Prefixes.Add(BaseUrl + "/");
        _listener.Start();
        _loop = Task.Run(LoopAsync);
    }

    public FakeRestRequest[] GetRequests()
    {
        lock (_requests) return [.. _requests];
    }

    private async Task LoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync().ConfigureAwait(false);
            }
            catch
            {
                break;
            }

            try
            {
                using var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8);
                var body = await reader.ReadToEndAsync().ConfigureAwait(false);
                var request = new FakeRestRequest(
                    context.Request.HttpMethod,
                    context.Request.Url!.AbsolutePath,
                    context.Request.Url.Query,
                    context.Request.Headers["Authorization"],
                    body,
                    context.Request.RemoteEndPoint?.Port ?? 0);
                lock (_requests) _requests.Add(request);

                var (status, responseBody) = await Handler(request, _cts.Token).ConfigureAwait(false);
                var bytes = Encoding.UTF8.GetBytes(responseBody);
                context.Response.StatusCode = status;
                context.Response.ContentType = "application/json";
                context.Response.ContentLength64 = bytes.Length;
                await context.Response.OutputStream.WriteAsync(bytes, 0, bytes.Length, _cts.Token).ConfigureAwait(false);
                context.Response.Close();
            }
            catch (Exception ex)
            {
                if (!_cts.IsCancellationRequested) _error = ex;
                try { context.Response.Abort(); } catch { }
            }
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _listener.Stop();
        try { _loop.Wait(TimeSpan.FromSeconds(3)); } catch { }
        _listener.Close();
        _cts.Dispose();
    }
}
