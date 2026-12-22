using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Trae de Meta las plantillas de una cuenta de WhatsApp vigente y deja su estado como Meta lo tiene, en su propia transacción:
/// cubre los webhooks perdidos y las plantillas del sistema creadas a mano en Meta, sin que un fallo en una cuenta revierta las
/// demás. Adentro de cada organización con el módulo prendido, además, crea en Meta las plantillas propias que falten en una
/// cuenta activa; con el módulo apagado no la atiende (modulos-habilitados.md).
/// </summary>
internal sealed partial class WhatsAppTemplateSyncService(IWhatsAppTemplateClient client,
    IWhatsAppTokenProtector protector, WhatsAppTemplateStateWriter states, WhatsAppModulePolicy module,
    WhatsAppTemplateOperationWriter writer, IWhatsAppTemplateOperationService operations, WhatsAppTemplateIssuer issuer, IUnitOfWork unitOfWork,
    ITenantContext tenant, TimeProvider clock, ILogger<WhatsAppTemplateSyncService> logger) : IWhatsAppTemplateSyncService
{
    public Task<Result<bool>> SyncAccountAsync(WhatsAppTemplateAccountRow account, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<bool>(logger, clock, "WhatsAppTemplateSyncAccount", async () =>
        {
            ArgumentNullException.ThrowIfNull(account);
            if (tenant.TenantId.HasValue && !await module.IsCurrentEnabledAsync(cancellationToken)
                || !await writer.CurrentAsync(account, cancellationToken)) return false;
            var listedAtUtc = clock.GetUtcNow().UtcDateTime;
            var listed = protector.TryUnprotect(account.ChannelId, account.EncryptedToken) is { } token
                ? await client.ListAsync(account.WabaId, token, cancellationToken)
                : Result.Failure<IReadOnlyList<WhatsAppMetaTemplate>>(WhatsAppErrors.NumberMetaRejected("190"));
            if (listed.IsFailure)
            {
                if (WhatsAppMetaErrors.IsTokenInvalid(listed.Error)) await operations.ReconnectAsync(account, cancellationToken);
                return listed.Error;
            }
            return await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                if (!await writer.CurrentAsync(account, ct)) return Result.Success(false);
                await states.ApplyAsync(account.WabaId, listed.Value, fullListAtUtc: listedAtUtc, ct);
                return Result.Success(true);
            }, CommitPolicy.OnSuccess, cancellationToken);
        });

    public Task<Result> SyncOrganizationMissingAsync(WhatsAppTemplateAccountRow account, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "WhatsAppTemplateSyncMissing", async () =>
        {
            ArgumentNullException.ThrowIfNull(account);
            if (tenant.TenantId.HasValue && !await module.IsCurrentEnabledAsync(cancellationToken)) return Result.Success();
            return await issuer.SubmitMissingAsync(account, cancellationToken);
        });
}
