using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Sincroniza lo que pidió un cambio (<see cref="SyncWhatsAppTemplates"/>) con los mismos pasos que la pasada diaria: cada
/// cuenta, y cada creación de lo que le falta a una organización, guardan en su propia transacción.
/// </summary>
internal sealed class WhatsAppTemplateSyncTriggerService(
    IWhatsAppTemplateSyncService sync,
    IWhatsAppChannelReader channels,
    ITenantContext tenant,
    TimeProvider clock,
    ILogger<WhatsAppTemplateSyncTriggerService> logger) : IWhatsAppTemplateSyncTriggerService
{
    public Task<Result> ConsumeAsync(SyncWhatsAppTemplates message, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "SyncWhatsAppTemplates", async () =>
        {
            ArgumentNullException.ThrowIfNull(message);
            if (message.TenantId != tenant.TenantId) throw new InvalidOperationException("The active scope does not own these templates.");
            var platform = message.TenantId is null;
            foreach (var account in await channels.ListTemplateAccountsAsync(platform, cancellationToken))
            {
                var synced = await sync.SyncAccountAsync(account, cancellationToken);
                if (!platform && synced is { IsSuccess: true, Value: true })
                    await sync.SyncOrganizationMissingAsync(account, cancellationToken);
            }

            return Result.Success();
        });
}
