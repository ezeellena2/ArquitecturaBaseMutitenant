using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;

/// <summary>
/// El número vigente de Plataforma en memoria, para ingreso, códigos y avisos. La primera
/// vez, en el arranque o en el primer uso, crea el número desde la configuración si hace falta (decisión 3) y lo lee;
/// después se relee tras cada cambio confirmado en esta instancia y de forma perezosa en segundo plano cuando una lectura
/// supera <see cref="WhatsAppOptions.ChannelRefreshSeconds"/> (KAN-425, sin sondeo en reposo).
/// </summary>
internal sealed class WhatsAppPlatformChannelState(
    IServiceScopeFactory scopes,
    IOptions<WhatsAppOptions> options,
    TimeProvider? clock = null,
    ILogger<WhatsAppPlatformChannelState>? logger = null)
    : IWhatsAppChannelCache, IDisposable
{
    private readonly TimeProvider timeProvider = clock ?? TimeProvider.System;
    private readonly ILogger log = logger ?? NullLogger<WhatsAppPlatformChannelState>.Instance;
    private readonly SemaphoreSlim gate = new(1, 1);
    private volatile bool loaded;
    private WhatsAppPlatformChannelRow? current;
    private long lastReadTicks;
    private int refreshing;
    private int disposed;

    internal WhatsAppPlatformChannelRow? Snapshot => Volatile.Read(ref current);

    internal WhatsAppPlatformChannelRow? Current
    {
        get
        {
            var snapshot = Snapshot;
            if (loaded) TriggerRefreshIfStale();
            return snapshot;
        }
    }

    public async ValueTask<WhatsAppPlatformChannelRow?> GetCurrentAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!loaded) await LoadAsync(ct);
        return Current;
    }

    public async Task LoadAsync(CancellationToken ct)
    {
        if (loaded) return;
        await gate.WaitAsync(ct);
        try
        {
            if (loaded) return;
            // El exportador de OpenAPI arma el host sin base.
            if (System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name is not "GetDocument.Insider")
            {
                var settings = options.Value;
                await using (var scope = scopes.CreateAsyncScope())
                    if (scope.ServiceProvider.GetService<IWhatsAppChannelBootstrapService>() is { } bootstrap)
                        await bootstrap.EnsurePlatformAsync(new WhatsAppPlatformConfiguration(settings.PhoneNumberId, settings.BusinessAccountId,
                            settings.DisplayPhoneNumber, settings.AccessToken), ct);
                await ReadAsync(ct);
            }
            else
            {
                Volatile.Write(ref lastReadTicks, timeProvider.GetUtcNow().UtcTicks);
            }

            loaded = true;
        }
        finally { gate.Release(); }
    }

    /// <summary>
    /// Solo relee, nunca crea: sin cargar no hay nada viejo en memoria y la carga la hace el primer uso. Corre después de un
    /// commit (<c>IAfterCommit</c>), donde no puede escribir, y también en el refresco perezoso. El candado ordena las
    /// relecturas con la carga y entre sí, así una lectura vieja no pisa a una nueva.
    /// </summary>
    public async Task RefreshAsync(CancellationToken ct)
    {
        if (Volatile.Read(ref disposed) != 0) return;
        await gate.WaitAsync(ct);
        try
        {
            if (loaded && Volatile.Read(ref disposed) == 0) await ReadAsync(ct);
        }
        finally
        {
            try { gate.Release(); }
            catch (ObjectDisposedException) when (Volatile.Read(ref disposed) != 0) { }
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) == 0)
        {
            gate.Dispose();
        }
    }

    private void TriggerRefreshIfStale()
    {
        if (Volatile.Read(ref disposed) != 0) return;

        var intervalTicks = TimeSpan.FromSeconds(Math.Max(1, options.Value.ChannelRefreshSeconds)).Ticks;
        if (timeProvider.GetUtcNow().UtcTicks - Volatile.Read(ref lastReadTicks) < intervalTicks) return;

        if (Interlocked.CompareExchange(ref refreshing, 1, 0) != 0) return;

        using (ExecutionContext.SuppressFlow())
        {
            _ = Task.Run(RefreshInBackgroundAsync);
        }
    }

    private async Task RefreshInBackgroundAsync()
    {
        try
        {
            await RefreshAsync(CancellationToken.None);
        }
        catch (ObjectDisposedException) when (Volatile.Read(ref disposed) != 0)
        {
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Volatile.Write(ref lastReadTicks, timeProvider.GetUtcNow().UtcTicks);
            ExceptionLog.Write(log, nameof(WhatsAppPlatformChannelState), ex);
        }
        finally
        {
            Volatile.Write(ref refreshing, 0);
        }
    }

    private async Task ReadAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var row = await scope.ServiceProvider.GetRequiredService<IWhatsAppChannelReader>().FindPlatformStateAsync(ct);
        Volatile.Write(ref current, row);
        Volatile.Write(ref lastReadTicks, timeProvider.GetUtcNow().UtcTicks);
    }
}
