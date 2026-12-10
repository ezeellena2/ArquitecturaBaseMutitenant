using System.Threading.RateLimiting;

namespace ArquitecturaBaseMultitenant.Api.Uploads;

/// <summary>Lugares para leer subidas en esta copia y una cola FIFO con un máximo de esperas por organización.</summary>
internal class UploadQueue(int concurrencyLimit, int queueLimit, int queuePerOrganization) : IDisposable
{
    private readonly ConcurrencyLimiter _copy = new(new ConcurrencyLimiterOptions
    {
        PermitLimit = concurrencyLimit,
        QueueLimit = queueLimit,
        QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
    });

    private readonly Lock _gate = new();
    private readonly Dictionary<Guid, int> _waiting = [];

    /// <summary>
    /// Un lugar de la copia para la organización (<see cref="Guid.Empty"/> fuera de una: el lado personal y Plataforma, juntos),
    /// que se devuelve al descartarlo;
    /// null si la cola está llena o la organización ya ocupa sus lugares en ella.
    /// </summary>
    public async ValueTask<IDisposable?> TryAcquireAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        var lease = _copy.AttemptAcquire();
        if (lease.IsAcquired) return lease;
        lease.Dispose();
        if (!TryWait(organizationId)) return null;
        try
        {
            lease = await _copy.AcquireAsync(1, cancellationToken);
        }
        finally
        {
            StopWaiting(organizationId);
        }
        if (lease.IsAcquired) return lease;
        lease.Dispose();
        return null;
    }

    public void Dispose() => _copy.Dispose();

    private bool TryWait(Guid organizationId)
    {
        lock (_gate)
        {
            var waiting = _waiting.GetValueOrDefault(organizationId);
            if (waiting >= queuePerOrganization) return false;
            _waiting[organizationId] = waiting + 1;
            return true;
        }
    }

    private void StopWaiting(Guid organizationId)
    {
        lock (_gate)
        {
            var waiting = _waiting[organizationId] - 1;
            if (waiting == 0) _waiting.Remove(organizationId);
            else _waiting[organizationId] = waiting;
        }
    }
}
