using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;

/// <summary>Qué categorías y tipos se miran y de quién es cada falla. Sin origen conocido se descarta la falla.</summary>
internal sealed record HelpdeskFailureSources(IReadOnlyCollection<Type> Categories, Func<HelpdeskFailureOrigin?> Origin,
    IReadOnlyCollection<Type> Exceptions);

/// <summary>Escucha la cola local por señal. No consulta la base para buscar trabajo ni inicia entregas externas.</summary>
internal sealed class HelpdeskFailureWorker(HelpdeskAvailability availability, HelpdeskFailurePump pump,
    HelpdeskFailureQueue queue, ILoggerFactory logs, TimeProvider time, HelpdeskFailureSources? sources = null)
    : IHostedService, IDisposable
{
    private readonly CancellationTokenSource stopping = new();
    private readonly Lock gate = new();
    private bool disposed;
    private Task listener = Task.CompletedTask;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (!availability.IsEnabled || sources is null) return Task.CompletedTask;
        cancellationToken.ThrowIfCancellationRequested();
        lock (gate)
        {
            if (disposed || stopping.IsCancellationRequested) return Task.CompletedTask;
            var token = stopping.Token;
            logs.AddProvider(new HelpdeskFailureLoggerProvider(queue, time, sources.Categories,
                () => token.IsCancellationRequested ? null : sources.Origin(), sources.Exceptions));
            listener = ListenAsync(token);
        }
        return Task.CompletedTask;
    }

    private async Task ListenAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
                await pump.ProcessNextAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // El host se detuvo mientras se esperaba una captura o se consumía una.
        }
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        // El host puede volver a detener el trabajador liberado mientras termina la última captura.
        Task pending;
        lock (gate)
        {
            if (!disposed) stopping.Cancel();
            pending = listener;
        }
        return pending.WaitAsync(cancellationToken);
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            try { stopping.Cancel(); }
            finally { stopping.Dispose(); }
        }
    }
}
