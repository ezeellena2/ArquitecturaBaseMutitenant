using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Sincroniza lo que pidió un cambio (<see cref="SyncWhatsAppTemplates"/>) con los mismos pasos que la pasada diaria: cada
/// cuenta, y cada creación de lo que le falta a una organización, guardan en su propia transacción. El aviso de una sola plantilla
/// la retoma y después relee la cuenta.
/// </summary>
internal sealed class WhatsAppTemplateSyncTriggerService(
    IWhatsAppTemplateSyncService sync,
    IWhatsAppChannelReader channels,
    WhatsAppTemplateIssuer issuer,
    IWhatsAppTemplateOperationService operations,
    WhatsAppTemplateRefreshRequester refreshes,
    IUnitOfWork unitOfWork,
    ITenantContext tenant,
    TimeProvider clock,
    ILogger<WhatsAppTemplateSyncTriggerService> logger) : IWhatsAppTemplateSyncTriggerService
{
    /// <summary>Lo que insiste un aviso general: unos cuatro intentos, para un corte breve de Meta.</summary>
    internal static readonly TimeSpan GeneralPatience = TimeSpan.FromMinutes(5);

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
                    // Meta pudo aprobarla antes de que se guardara su alta, y ese aviso se descarta mientras está en curso. Si esta
                    // lectura falla no se reintenta: la repiten abrir la pantalla y la pasada diaria.
                    if (resumed.IsSuccess) await sync.SyncAccountAsync(account, cancellationToken);
                    else if (await CanPassAsync(resumed.Error, account, cancellationToken)) passing ??= resumed.Error;
                    continue;
                }
                var synced = await sync.SyncAccountAsync(account, cancellationToken);
                if (synced.IsFailure && await CanPassAsync(synced.Error, account, cancellationToken)) passing ??= synced.Error;
                if (synced is { IsSuccess: true, Value: true })
                {
                    var missing = await sync.SyncOrganizationMissingAsync(account, cancellationToken);
                    if (missing.IsFailure && await CanPassAsync(missing.Error, account, cancellationToken)) passing ??= missing.Error;
                }
            }

            // Las demás cuentas ya corrieron. El mensaje declara que un fallo se reintenta (RetriesFailures).
            return passing is null || HasInsistedEnough(message) ? Result.Success() : passing;
        });

    public Task<Result> RequestAsync(Guid channelId, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "RequestWhatsAppTemplateSync", () => unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await refreshes.SendAsync(tenant.TenantId is null, [channelId], ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, cancellationToken));

    /// <summary>
    /// Un token rechazado ya pidió reconectar ese número: repetirlo no cambia nada, salvo que la cuenta tenga otro. El intento siguiente
    /// sigue por ese.
    /// </summary>
    private async Task<bool> CanPassAsync(Error error, WhatsAppTemplateAccountRow account, CancellationToken ct) =>
        !WhatsAppMetaErrors.IsTokenInvalid(error) || (await channels.ListTemplateAccountsAsync(tenant.TenantId is null, ct))
            .Any(other => other.WabaId == account.WabaId && other.ChannelId != account.ChannelId);

    // Abrir la pantalla deja uno cada diez minutos: si cada uno insistiera un día, una cuenta con un error fijo taparía la cola.
    private bool HasInsistedEnough(SyncWhatsAppTemplates message) => message.OperationId is null
        && message.RequestedAtUtc is { } requestedAtUtc && clock.GetUtcNow().UtcDateTime - requestedAtUtc >= GeneralPatience;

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
            // El aviso general solo relee la cuenta: cada plantilla pendiente tiene el suyo, y la que no lo tiene la retoma la pasada diaria.
            if (tenant.TenantId != message.TenantId || message.OperationId is not { } operation) return Result.Success();
            foreach (var account in await AccountsAsync(message, ct))
                await operations.FinishAsync(account, operation, null, "retries_exhausted", false, ct);
            return Result.Success();
        });
}
