using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Pide sincronizar las plantillas de las cuentas de la organización o de Plataforma cuando algo cambia (KAN-703): al conectar
/// un número y al abrir la pantalla, esto último como mucho una vez cada <see cref="MinimumInterval"/> por cuenta. La respuesta
/// muestra lo guardado y no espera a Meta. Corre dentro de la transacción que abre el servicio.
/// </summary>
internal sealed class WhatsAppTemplateRefreshRequester(IWhatsAppChannelReader channels, IWhatsAppTemplateRefreshRepository refreshes,
    IMessageQueue queue, ITenantContext tenant, TimeProvider clock)
{
    internal static readonly TimeSpan MinimumInterval = TimeSpan.FromMinutes(10);

    internal async Task<Result> RequestAsync(bool platform, CancellationToken cancellationToken)
    {
        var accounts = await channels.ListTemplateAccountsAsync(platform, cancellationToken);
        if (accounts.Count == 0) return Result.Success();
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (await refreshes.TryClaimAsync([.. accounts.Select(account => account.WabaId)], nowUtc, nowUtc - MinimumInterval, cancellationToken))
            await SendAsync(platform, cancellationToken);
        return Result.Success();
    }

    /// <summary>La cuenta recién conectada trae su estado de Meta y recibe lo que le falte sin esperar la pasada diaria.</summary>
    internal async Task<Result<WhatsAppConnectedChannel>> ConnectedAsync(Result<WhatsAppConnectedChannel> connected, bool platform,
        CancellationToken cancellationToken)
    {
        if (connected.IsSuccess) await SendAsync(platform, cancellationToken);
        return connected;
    }

    private Task SendAsync(bool platform, CancellationToken cancellationToken) =>
        queue.SendAsync(new SyncWhatsAppTemplates(platform ? null : tenant.RequiredTenantId), cancellationToken);
}
