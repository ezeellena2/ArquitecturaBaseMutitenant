using Microsoft.Extensions.Hosting;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;

/// <summary>
/// Arranque de un solo paso del canal de Plataforma (ADR 0076 §5, KAN-425): asegura el número configurado y carga el estado
/// inicial en memoria antes de aceptar pedidos, sin ningún bucle periódico en segundo plano.
/// </summary>
internal sealed class WhatsAppPlatformChannelBootstrap(WhatsAppPlatformChannelState state) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken) => state.LoadAsync(cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
