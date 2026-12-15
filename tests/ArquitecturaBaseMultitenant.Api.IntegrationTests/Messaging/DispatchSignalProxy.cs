using System.Net;
using System.Net.Sockets;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

/// <summary>Silencia servidor → cliente en la primera sesión. Solo el cliente puede detectar y cortar la sesión muda.</summary>
internal sealed class DispatchSignalProxy : IAsyncDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly List<Task> _sessions = [];
    private readonly Task _accept;
    private volatile bool _silent;

    internal DispatchSignalProxy(string host, int port)
    {
        _listener.Start();
        _accept = AcceptAsync(host, port);
    }

    internal int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;
    internal void Freeze() => _silent = true;
    internal void Disconnect()
    {
        _stop.Cancel();
        _listener.Stop();
    }

    private async Task AcceptAsync(string host, int port)
    {
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                var peer = await _listener.AcceptTcpClientAsync(_stop.Token);
                _sessions.Add(BridgeAsync(host, port, peer, _sessions.Count == 0));
            }
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested) { }
    }

    private async Task BridgeAsync(string host, int port, TcpClient client, bool first)
    {
        using var peer = client;
        using var server = new TcpClient();
        using var life = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        try
        {
            await server.ConnectAsync(host, port, life.Token);
            var send = ForwardAsync(peer.GetStream(), server.GetStream(), false, life.Token);
            var receive = ForwardAsync(server.GetStream(), peer.GetStream(), first, life.Token);
            await Task.WhenAny(send, receive);
            await life.CancelAsync();
            await Task.WhenAll(send, receive);
        }
        catch (Exception failure) when (failure is IOException or OperationCanceledException or SocketException) { }
    }

    private async Task ForwardAsync(NetworkStream from, NetworkStream to, bool first, CancellationToken ct)
    {
        var buffer = new byte[8192];
        while (true)
        {
            var count = await from.ReadAsync(buffer, ct);
            if (count == 0) return;
            if (first && _silent) continue;
            await to.WriteAsync(buffer.AsMemory(0, count), ct);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        await _accept;
        _listener.Stop();
        await Task.WhenAll(_sessions);
        _stop.Dispose();
    }
}
