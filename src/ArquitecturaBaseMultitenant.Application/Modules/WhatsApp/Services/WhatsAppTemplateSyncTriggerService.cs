using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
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
    IWhatsAppTemplateReader templates,
    WhatsAppTemplateIssuer issuer,
    IWhatsAppTemplateOperationService operations,
    ITenantContext tenant,
    TimeProvider clock,
    ILogger<WhatsAppTemplateSyncTriggerService> logger) : IWhatsAppTemplateSyncTriggerService
{
    public Task<Result> ConsumeAsync(SyncWhatsAppTemplates message, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "SyncWhatsAppTemplates", async () =>
        {
            ArgumentNullException.ThrowIfNull(message);
            if (message.TenantId != tenant.TenantId) throw Invariant.Broken("The active scope does not own these templates.");
            var accounts = await AccountsAsync(message, cancellationToken);
            Error? passing = null;
            foreach (var account in accounts)
            {
                if (message.OperationId is { } id)
                {
                    var resumed = await issuer.ExecuteAsync(account, id, true, cancellationToken);
                    if (resumed.IsFailure && !WhatsAppMetaErrors.IsTokenInvalid(resumed.Error)) passing ??= resumed.Error;
                    continue;
                }
                var synced = await sync.SyncAccountAsync(account, cancellationToken);
                // El token rechazado ya pidió reconectar el número: repetirlo no cambia nada.
                if (synced.IsFailure && !WhatsAppMetaErrors.IsTokenInvalid(synced.Error)) passing ??= synced.Error;
                if (synced is { IsSuccess: true, Value: true })
                {
                    var missing = await sync.SyncOrganizationMissingAsync(account, cancellationToken);
                    if (missing.IsFailure && !WhatsAppMetaErrors.IsTokenInvalid(missing.Error)) passing ??= missing.Error;
                }
            }

            // Las demás cuentas ya corrieron. El mensaje declara que un fallo se reintenta (RetriesFailures).
            return passing is null ? Result.Success() : passing;
        });

    private async Task<IReadOnlyList<WhatsAppTemplateAccountRow>> AccountsAsync(SyncWhatsAppTemplates message, CancellationToken ct)
    {
        var accounts = await channels.ListTemplateAccountsAsync(tenant.TenantId is null, ct);
        var selected = accounts.Where(account => message.ChannelIds.Contains(account.ChannelId)).ToList();
        if (selected.Count == message.ChannelIds.Count) return selected;

        // El sobre pudo quedar dirigido al número que se desconectó. Solo su misma cuenta y dueño pueden retomarlo.
        foreach (var sourceId in message.ChannelIds.Distinct().Except(selected.Select(account => account.ChannelId)).ToArray())
        {
            var source = await channels.FindSendingAsync(sourceId, string.Empty, ct);
            if (source is null || source.OrganizationId != tenant.TenantId) continue;
            var remaining = accounts.FirstOrDefault(account => account.WabaId == source.WabaId && account.OrganizationId == source.OrganizationId);
            if (remaining is not null && !selected.Contains(remaining)) selected.Add(remaining);
        }
        return selected;
    }

    public Task GiveUpAsync(SyncWhatsAppTemplates message, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "WhatsAppTemplateGiveUp", async () =>
        {
            if (tenant.TenantId != message.TenantId) return Result.Success();
            foreach (var account in await AccountsAsync(message, ct))
            {
                IReadOnlyList<Guid> pending = message.OperationId is { } id ? [id]
                    : await templates.ListOperationsAsync(account.WabaId, account.ChannelId, tenant.TenantId, ct);
                foreach (var operation in pending)
                    await operations.FinishAsync(account, operation, null, "retries_exhausted", false, ct);
            }
            return Result.Success();
        });
}
