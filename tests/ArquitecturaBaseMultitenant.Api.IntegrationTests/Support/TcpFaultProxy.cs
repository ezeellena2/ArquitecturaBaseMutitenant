using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading.Channels;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>
/// Un proxy TCP chico para las fallas de red que no son «apagado» (KAN-729), sin Toxiproxy: escucha en 127.0.0.1 en un
/// puerto libre y reenvía al puerto real del contenedor. La prueba puede demorar las respuestas del servidor (un Redis
/// lento), retenerlas (un commit que llegó pero cuya respuesta se perdió) o cortar con RST las conexiones abiertas (una base
/// que se cae). Después de un corte las conexiones nuevas siguen entrando: la red vuelve.
/// </summary>
internal sealed class TcpFaultProxy : IAsyncDisposable
{
    private const int BufferSize = 16 * 1024;
    private readonly Socket _listener = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
    private readonly DnsEndPoint _target;
    private readonly CancellationTokenSource _stop = new();
    private readonly ConcurrentDictionary<Link, byte> _links = new();
    private readonly Task _accepting;
    private long _delayTicks;
    private int _holding;

    private TcpFaultProxy(string host, int port)
    {
        _target = new DnsEndPoint(host, port);
        _listener.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        _listener.Listen(128);
        Port = ((IPEndPoint)_listener.LocalEndPoint!).Port;
        _accepting = AcceptAsync();
    }

    /// <summary>El puerto local al que se apunta la cadena de conexión.</summary>
    public int Port { get; }

    /// <summary>Cuánto tarda en llegar cada respuesta del servidor; cero, sin demora. Vale también para lo que ya viaja.</summary>
    public TimeSpan ResponseDelay
    {
        get => TimeSpan.FromTicks(Interlocked.Read(ref _delayTicks));
        set => Interlocked.Exchange(ref _delayTicks, value.Ticks);
    }

    /// <summary>
    /// Con <c>true</c>, lo que el cliente manda sigue llegando al servidor, pero las respuestas se descartan: el cliente queda
    /// esperando hasta que <see cref="CutAll"/> le corta la conexión.
    /// </summary>
    public bool HoldResponses
    {
        get => Volatile.Read(ref _holding) == 1;
        set => Volatile.Write(ref _holding, value ? 1 : 0);
    }

    public static TcpFaultProxy Start(string host, int port) => new(host, port);

    /// <summary>Corta con RST todas las conexiones abiertas, de los dos lados; devuelve cuántas cortó.</summary>
    public int CutAll()
    {
        var cut = 0;
        foreach (var link in _links.Keys)
        {
            if (link.Abort()) cut++;
            _links.TryRemove(link, out _);
        }

        return cut;
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        _listener.Dispose();
        CutAll();
        try
        {
            await _accepting;
        }
        catch (Exception exception) when (exception is OperationCanceledException or SocketException or ObjectDisposedException)
        {
            // El listener se cerró: no hay nada más que aceptar.
        }

        _stop.Dispose();
    }

    private async Task AcceptAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            var client = await _listener.AcceptAsync(_stop.Token);
            _ = Task.Run(() => ConnectAsync(client), CancellationToken.None);
        }
    }

    private async Task ConnectAsync(Socket client)
    {
        var upstream = new Socket(SocketType.Stream, ProtocolType.Tcp);
        var link = new Link(client, upstream);
        try
        {
            await upstream.ConnectAsync(_target, _stop.Token);
        }
        catch (Exception exception) when (exception is SocketException or OperationCanceledException or ObjectDisposedException)
        {
            link.Abort();
            return;
        }

        _links.TryAdd(link, 0);
        // Si el proxy se apagó mientras conectaba, no queda una conexión suelta.
        if (_stop.IsCancellationRequested)
        {
            link.Abort();
            return;
        }

        await Task.WhenAll(
            PumpAsync(link, client, upstream, toClient: false),
            PumpAsync(link, upstream, client, toClient: true));
        _links.TryRemove(link, out _);
    }

    private async Task PumpAsync(Link link, Socket from, Socket to, bool toClient)
    {
        var pending = Channel.CreateUnbounded<(long Due, byte[] Data)>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });
        var writing = WriteAsync(link, to, pending.Reader);
        var buffer = new byte[BufferSize];
        try
        {
            while (true)
            {
                var read = await from.ReceiveAsync(buffer, SocketFlags.None, _stop.Token);
                if (read == 0) break;
                if (toClient && HoldResponses) continue;
                var due = toClient ? Stopwatch.GetTimestamp() + Stopwatch.Frequency * ResponseDelay.Ticks / TimeSpan.TicksPerSecond : 0;
                pending.Writer.TryWrite((due, buffer.AsSpan(0, read).ToArray()));
            }
        }
        catch (Exception exception) when (exception is SocketException or OperationCanceledException or ObjectDisposedException)
        {
            // La conexión se cortó o el proxy se apaga: se cierra el otro lado.
        }
        finally
        {
            pending.Writer.TryComplete();
        }

        await writing;
        link.Abort();
    }

    private async Task WriteAsync(Link link, Socket to, ChannelReader<(long Due, byte[] Data)> pending)
    {
        try
        {
            await foreach (var (due, data) in pending.ReadAllAsync(_stop.Token))
            {
                var wait = Stopwatch.GetElapsedTime(Stopwatch.GetTimestamp(), due);
                if (wait > TimeSpan.Zero) await Task.Delay(wait, _stop.Token);
                if (link.IsAborted) return;
                await to.SendAsync(data, SocketFlags.None, _stop.Token);
            }
        }
        catch (Exception exception) when (exception is SocketException or OperationCanceledException or ObjectDisposedException)
        {
            link.Abort();
        }
    }

    /// <summary>Un par cliente-servidor. Abortar cierra los dos sockets sin espera (RST) una sola vez.</summary>
    private sealed class Link(Socket client, Socket upstream)
    {
        private int _aborted;

        public bool IsAborted => Volatile.Read(ref _aborted) == 1;

        public bool Abort()
        {
            if (Interlocked.Exchange(ref _aborted, 1) == 1) return false;
            Reset(client);
            Reset(upstream);
            return true;
        }

        private static void Reset(Socket socket)
        {
            try
            {
                socket.LingerState = new LingerOption(true, 0);
            }
            catch (Exception exception) when (exception is SocketException or ObjectDisposedException)
            {
                // Ya estaba cerrado: no hace falta forzar el RST.
            }

            socket.Dispose();
        }
    }
}
