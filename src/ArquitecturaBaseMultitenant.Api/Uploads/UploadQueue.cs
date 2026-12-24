namespace ArquitecturaBaseMultitenant.Api.Uploads;

/// <summary>Una cola FIFO por copia que conserva las reservas al actualizar sus límites.</summary>
internal class UploadQueue(int concurrencyLimit, int queueLimit, int queuePerOrganization) : IDisposable
{
    private readonly Lock _gate = new();
    private readonly LinkedList<Waiting> _queue = new();
    private int _active;
    private int _concurrency = concurrencyLimit;
    private int _queueLimit = queueLimit;
    private int _perOrganization = queuePerOrganization;
    private bool _disposed;
    private uint? _configurationVersion;

    internal void Configure(int concurrency, int queue, int perOrganization, uint? version = null)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (version is { } incoming && _configurationVersion is { } current && unchecked((int)(incoming - current)) < 0) return;
            if (version is not null) _configurationVersion = version;
            _concurrency = concurrency;
            _queueLimit = queue;
            _perOrganization = perOrganization;
            Drain();
        }
    }

    public async ValueTask<IDisposable?> TryAcquireAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Waiting waiting;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_queue.Count == 0 && _active < _concurrency)
            {
                _active++;
                return new Slot(this);
            }
            if (_queue.Count >= _queueLimit || _queue.Count(value => value.OrganizationId == organizationId) >= _perOrganization)
                return null;
            waiting = new(organizationId);
            waiting.Node = _queue.AddLast(waiting);
        }
        using var registration = cancellationToken.Register(() => Cancel(waiting, cancellationToken));
        return await waiting.Completion.Task;
    }

    private void Cancel(Waiting waiting, CancellationToken token)
    {
        lock (_gate)
        {
            if (waiting.Node?.List is null) return;
            _queue.Remove(waiting.Node);
            waiting.Completion.TrySetCanceled(token);
            Drain();
        }
    }

    private void Release()
    {
        lock (_gate)
        {
            _active--;
            Drain();
        }
    }

    private void Drain()
    {
        while (!_disposed && _active < _concurrency && _queue.First is { } first)
        {
            _queue.RemoveFirst();
            _active++;
            first.Value.Completion.TrySetResult(new Slot(this));
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            foreach (var waiting in _queue) waiting.Completion.TrySetResult(null);
            _queue.Clear();
        }
    }

    private sealed class Waiting(Guid organizationId)
    {
        internal Guid OrganizationId { get; } = organizationId;
        internal LinkedListNode<Waiting>? Node { get; set; }
        internal TaskCompletionSource<IDisposable?> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private sealed class Slot(UploadQueue owner) : IDisposable
    {
        private UploadQueue? _owner = owner;
        public void Dispose() => Interlocked.Exchange(ref _owner, null)?.Release();
    }
}
