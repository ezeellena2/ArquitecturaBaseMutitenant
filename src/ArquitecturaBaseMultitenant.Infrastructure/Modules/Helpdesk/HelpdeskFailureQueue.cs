using System.Diagnostics.CodeAnalysis;
using System.Threading.Channels;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;

/// <summary>Cola local de captura técnica. El escritor nunca espera a que el procesador se libere.</summary>
internal sealed class HelpdeskFailureQueue
{
    internal const int Capacity = 256;
    // Con Wait, TryWrite devuelve false al llenarse. Nunca se llama a WriteAsync.
    private readonly Channel<HelpdeskFailure> channel = Channel.CreateBounded<HelpdeskFailure>(
        new BoundedChannelOptions(Capacity) { FullMode = BoundedChannelFullMode.Wait, AllowSynchronousContinuations = false });
    private readonly AsyncLocal<bool> suppressed = new();
    private long dropped;

    internal long Dropped => Interlocked.Read(ref dropped);
    internal void RecordDrop() => Interlocked.Increment(ref dropped);
    internal bool Suppressed => suppressed.Value;

    // Una misma falla pasa por varios registros del mismo pedido: cuenta la primera, que es la más cercana al problema.
    // Sin tipo de excepción no se sabe si es la misma: solo se descarta la repetición exacta.
    private readonly Lock recentGate = new();
    private readonly HashSet<(string Trace, Guid? Organization, string Type)> recent = [];
    private readonly Queue<(string Trace, Guid? Organization, string Type)> order = new();

    internal void Write(HelpdeskFailure failure)
    {
        if (failure.TraceId is { } trace && !IsFirst((trace, failure.Key.OrganizationId, failure.ExceptionType ?? failure.Key.Fingerprint))) return;
        if (!channel.Writer.TryWrite(failure)) RecordDrop();
    }

    private bool IsFirst((string Trace, Guid? Organization, string Type) seen)
    {
        lock (recentGate)
        {
            if (!recent.Add(seen)) return false;
            order.Enqueue(seen);
            if (order.Count > Capacity) recent.Remove(order.Dequeue());
            return true;
        }
    }

    internal bool TryRead([NotNullWhen(true)] out HelpdeskFailure? failure) => channel.Reader.TryRead(out failure);

    internal ValueTask<bool> WaitToReadAsync(CancellationToken ct) => channel.Reader.WaitToReadAsync(ct);

    /// <summary>Usar mientras se captura o procesa una falla para no reportar el propio procesamiento.</summary>
    internal IDisposable Suppress()
    {
        var previous = suppressed.Value;
        suppressed.Value = true;
        return new Lease(suppressed, previous);
    }

    private sealed class Lease(AsyncLocal<bool> slot, bool previous) : IDisposable
    {
        private int disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) == 0) slot.Value = previous;
        }
    }
}
