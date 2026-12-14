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
internal sealed partial class WhatsAppTemplateSyncService(IWhatsAppTemplateReader templates, IWhatsAppTemplateClient client,
    IWhatsAppTokenProtector protector, WhatsAppTemplateStateWriter states, WhatsAppModulePolicy module,
    WhatsAppChannelUsageWriter usage, IWhatsAppChannelCache cache, IUnitOfWork unitOfWork,
    IWhatsAppChannelReader channels, TimeProvider clock, ILogger<WhatsAppTemplateSyncService> logger) : IWhatsAppTemplateSyncService
{
    public Task<Result<bool>> SyncAccountAsync(WhatsAppTemplateAccountRow account, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<bool>(logger, clock, "WhatsAppTemplateSyncAccount", async () =>
        {
            ArgumentNullException.ThrowIfNull(account);
            if (protector.TryUnprotect(account.ChannelId, account.EncryptedToken) is not { } token) return false;
            // Se toma antes de pedir la lista: lo que se emita y guarde mientras Meta responde no figura en ella y no se borra.
            var listedAtUtc = clock.GetUtcNow().UtcDateTime;
            var listed = await client.ListAsync(account.WabaId, token, cancellationToken);
            if (listed.IsFailure)
            {
                if (!WhatsAppMetaErrors.IsTokenInvalid(listed.Error)) return listed.Error;
                var platformUpdated = await unitOfWork.ExecuteInTransactionAsync(
                    async ct => Result.Success(
                        await usage.MarkReconnectRequiredChannelAsync(account.WabaId, account.ChannelId, account.EncryptedToken, ct)),
                    CommitPolicy.OnSuccess, cancellationToken);
                if (platformUpdated is { IsSuccess: true, Value: true })
                    await cache.RefreshAsync(cancellationToken);
                return listed.Error;
            }
            var pendingDeletions = await templates.ListPendingDeletionNamesAsync(account.WabaId, cancellationToken);
            HashSet<string>? confirmedDeleted = null;
            if (pendingDeletions.Count > 0)
            {
                var presentNames = listed.Value.Select(item => item.MetaName).ToHashSet(StringComparer.Ordinal);
                foreach (var metaName in pendingDeletions.Where(presentNames.Contains))
                {
                    var deleted = await client.DeleteAsync(account.WabaId, token, metaName, cancellationToken);
                    if (deleted.IsSuccess) (confirmedDeleted ??= new(StringComparer.Ordinal)).Add(metaName);
                    else LogDeleteFailed(logger, account.ChannelId, deleted.Error.Code,
                        deleted.Error.Metadata?.GetValueOrDefault("metaCode") as string ?? "none");
                }
            }
            WhatsAppMetaTemplate[] remaining = confirmedDeleted is null
                ? [.. listed.Value]
                : [.. listed.Value.Where(item => !confirmedDeleted.Contains(item.MetaName))];
            return await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                await states.ApplyAsync(account.WabaId, remaining, fullListAtUtc: listedAtUtc, ct);
                return Result.Success(true);
            }, CommitPolicy.OnSuccess, cancellationToken);
        });

    public Task<Result> SyncOrganizationMissingAsync(WhatsAppTemplateAccountRow account, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "WhatsAppTemplateSyncMissing", async () =>
        {
            ArgumentNullException.ThrowIfNull(account);
            if (!await module.IsCurrentEnabledAsync(cancellationToken)) return Result.Success();
            var missing = await templates.ListMissingInAccountAsync(account.WabaId, cancellationToken);
            if (missing.Count == 0) return Result.Success();
            if (protector.TryUnprotect(account.ChannelId, account.EncryptedToken) is not { } token) return Result.Success();
            var issued = new List<WhatsAppMetaTemplate>(missing.Count);
            var tokenInvalid = false;
            foreach (var template in missing)
            {
                // El número pudo desconectarse mientras se esperaba a Meta: solo se crea con uno que sigue conectado acá.
                var connected = await channels.ListTemplateAccountsAsync(platform: false, cancellationToken);
                if (!connected.Any(row => row.ChannelId == account.ChannelId && row.WabaId == account.WabaId)) break;
                var created = await client.CreateAsync(account.WabaId, token, WhatsAppTemplateIssuer.Submission(template), cancellationToken);
                if (created.IsSuccess) issued.Add(created.Value);
                // Se vuelve a intentar en la vuelta siguiente; sin rastro no se sabría por qué la cuenta sigue sin la plantilla.
                else
                {
                    if (WhatsAppMetaErrors.IsTokenInvalid(created.Error)) tokenInvalid = true;
                    LogCreateFailed(logger, template.Id, account.ChannelId, created.Error.Code,
                        created.Error.Metadata?.GetValueOrDefault("metaCode") as string ?? "none");
                }
            }
            if (!tokenInvalid && issued.Count == 0) return Result.Success();
            var saved = await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                var platformUpdated = tokenInvalid
                    && await usage.MarkReconnectRequiredChannelAsync(account.WabaId, account.ChannelId, account.EncryptedToken, ct);
                if (issued.Count > 0)
                    await states.RecordIssuedAsync(account.WabaId, issued, ct);
                return Result.Success(platformUpdated);
            }, CommitPolicy.OnSuccess, cancellationToken);
            if (saved is { IsSuccess: true, Value: true })
                await cache.RefreshAsync(cancellationToken);
            return saved.IsSuccess ? Result.Success() : saved.Error;
        });

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "WhatsApp template {TemplateId} could not be created in Meta for the account of number {ChannelId}: {ErrorCode} ({MetaCode})")]
    private static partial void LogCreateFailed(ILogger logger, Guid templateId, Guid channelId, string errorCode, string metaCode);

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "Pending WhatsApp template could not be deleted in Meta for the account of number {ChannelId}: {ErrorCode} ({MetaCode})")]
    private static partial void LogDeleteFailed(ILogger logger, Guid channelId, string errorCode, string metaCode);
}
