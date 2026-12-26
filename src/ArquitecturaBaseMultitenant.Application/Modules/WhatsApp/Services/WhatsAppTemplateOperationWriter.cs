using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>La intención y su aviso se confirman junto al cambio local. Una fila por cuenta, nombre e idioma.</summary>
internal sealed class WhatsAppTemplateOperationWriter(IWhatsAppTemplateStateRepository states, IWhatsAppChannelReader channels,
    IWhatsAppTemplateReader templates, IWhatsAppSystemTemplates system, ITenantContext tenant, IMessageQueue queue, TimeProvider clock)
{
    internal static readonly TimeSpan RecoveryDelay = TimeSpan.FromMinutes(3);

    internal bool Reserved(string name) => tenant.TenantId is null && system.List().Any(item => item.MetaName == name);

    internal async Task<List<(WhatsAppTemplateAccountRow Account, Guid Id)>> PrepareAsync(WhatsAppTemplateBase template, bool removing,
        CancellationToken ct)
    {
        var accounts = await channels.ListTemplateAccountsAsync(tenant.TenantId is null, ct);
        var requests = new List<(WhatsAppTemplateAccountRow, Guid)>();
        foreach (var account in accounts.OrderBy(row => row.WabaId, StringComparer.Ordinal))
            if (await RequestAsync(account, template.Id, template.MetaName, template.MetaLanguage, template.Category, removing ? template.Version : null, ct) is { } id)
                requests.Add((account, id));
        return requests;
    }

    internal async Task<Result<List<(WhatsAppTemplateAccountRow Account, Guid Id)>>> RemoveAsync<T>(
        Guid id, uint? version, Func<Guid, uint?, CancellationToken, Task<T?>> load, Action<T> remove, CancellationToken ct)
        where T : WhatsAppTemplateBase
    {
        if (version is null || await load(id, version, ct) is not { } template) return WhatsAppErrors.TemplateNotFound;
        remove(template);
        return await PrepareAsync(template, true, ct);
    }

    internal async Task<Guid?> RequestAsync(WhatsAppTemplateAccountRow account, Guid templateId, string name, string language,
        WhatsAppTemplateCategory category, uint? removalVersion, CancellationToken ct)
    {
        if (Reserved(name)) return null;
        await states.LockAsync(account.WabaId, ct);
        if (!await CurrentAsync(account, ct)) return null;
        var row = (await states.ListAsync(account.WabaId, ct)).SingleOrDefault(item => item.MetaName == name && item.MetaLanguage == language);
        var now = clock.GetUtcNow().UtcDateTime;
        if (removalVersion.HasValue)
        {
            if (row is null || row.PendingDeletion || row.ReviewReason is not null) return null;
            if (row.SourceTemplateId != templateId || row.SourceVersion != removalVersion || row.SourceOrganizationId != tenant.TenantId
                || row.IsUnowned || row.MetaTemplateId is null)
            {
                row.RequireReview("ownership_unconfirmed", now);
                return null;
            }
            row.RequestRemoval(now);
        }
        else
        {
            if (row is not null)
            {
                if (row.IsUnowned && row.OperationId is null && row.ReviewReason is null) row.RequireReview("name_taken", now);
                return null;
            }
            row = WhatsAppTemplateState.Create(account.WabaId, name, language, category, now);
            row.RequestCreation(templateId, tenant.TenantId, account.ChannelId);
            states.Add(row);
        }
        await ScheduleAsync(account, row, RecoveryDelay, ct);
        return row.OperationId;
    }

    internal async Task ScheduleAsync(WhatsAppTemplateAccountRow account, WhatsAppTemplateState row, TimeSpan delay, CancellationToken ct)
    {
        // Cada aviso retoma solo su operación: uno que agota los intentos no deja en revisión a las demás de la cuenta.
        await queue.SendAsync(new SyncWhatsAppTemplates(tenant.TenantId, [account.ChannelId]) { OperationId = row.OperationId }, delay, ct);
    }

    internal async Task DisconnectAsync(WhatsAppChannel number, CancellationToken ct)
    {
        await states.LockAsync(number.WabaId, ct);
        var next = (await channels.ListAccountNumbersAsync(number.WabaId, ct))
            .FirstOrDefault(other => other.ChannelId != number.Id && other.OrganizationId == tenant.RequiredTenantId);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        foreach (var row in await states.ListAsync(number.WabaId, ct))
        {
            if (row.SourceOrganizationId != tenant.RequiredTenantId || row.SourceChannelId != number.Id) continue;
            if (next is not null)
            {
                row.MoveToChannel(next.ChannelId);
                // El aviso que tenía pudo salir ya por el que se va. El nuevo espera a que venza su reserva.
                if (row.OperationId is not null) await ScheduleAsync(next, row, RecoveryDelay, ct);
            }
            // Lo que ya estaba en revisión conserva su motivo: reconectar la cuenta no lo resuelve.
            else if (row.ReviewReason is null) row.RequireReview(WhatsAppTemplateState.AccountDisconnected, nowUtc);
        }
    }

    /// <summary>
    /// La organización volvió a conectar la cuenta: retoma por este número lo que frenó la desconexión, y nada más. Una plantilla que
    /// borró mientras tanto sigue en revisión: ya no está en la app, y conectar un número no la borra de Meta.
    /// </summary>
    internal async Task ReconnectAsync(WhatsAppChannel number, CancellationToken ct)
    {
        await states.LockAsync(number.WabaId, ct);
        var stopped = (await states.ListAsync(number.WabaId, ct)).Where(row => row.SourceOrganizationId == tenant.RequiredTenantId
            && row.ReviewReason == WhatsAppTemplateState.AccountDisconnected).ToArray();
        if (stopped.Length == 0) return;
        var kept = (await templates.ListOrganizationByIdsAsync([.. stopped.Select(row => row.SourceTemplateId).OfType<Guid>()], ct))
            .Select(template => template.Id).ToHashSet();
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        foreach (var row in stopped)
            if (row.RemovalRequestedAtUtc is not null || row.SourceTemplateId is { } id && kept.Contains(id))
                row.ResumeAfterReconnection(number.Id, nowUtc);
    }

    internal async Task<bool> CurrentAsync(WhatsAppTemplateAccountRow account, CancellationToken ct) =>
        await channels.FindSendingAsync(account.ChannelId, string.Empty, ct) is { } current
        && current.OrganizationId == tenant.TenantId && current.WabaId == account.WabaId
        && current.Status is not (WhatsAppNumberStatus.Disconnected or WhatsAppNumberStatus.ReconnectRequired) && current.EncryptedToken.AsSpan().SequenceEqual(account.EncryptedToken);

    /// <summary>
    /// La plantilla es de la cuenta y de su dueño, no del número: cualquiera de los suyos retoma lo que otro empezó, aunque ese pida
    /// reconectarse o ya no esté. El que la retoma queda a cargo.
    /// </summary>
    internal async Task<WhatsAppTemplateState?> LockAsync(WhatsAppTemplateAccountRow account, Guid operationId, CancellationToken ct)
    {
        await states.LockAsync(account.WabaId, ct);
        return (await states.ListAsync(account.WabaId, ct)).SingleOrDefault(row =>
            row.SourceOrganizationId == tenant.TenantId && row.OperationId == operationId);
    }

    /// <summary>Solo si este número sigue a cargo: si mientras tanto pasó a otro, lo que haya contestado Meta lo resuelve ese.</summary>
    internal async Task<WhatsAppTemplateState?> LockHeldAsync(WhatsAppTemplateAccountRow account, Guid operationId, CancellationToken ct) =>
        await LockAsync(account, operationId, ct) is { } row && row.SourceChannelId == account.ChannelId ? row : null;

    /// <summary>
    /// El número dejó de servir con el pedido en curso. Si la cuenta tiene uno que sirve, sigue ese: lo que contestó Meta vale igual,
    /// porque la plantilla es de la cuenta. Devuelve null si no queda ninguno.
    /// </summary>
    internal async Task<WhatsAppTemplateAccountRow?> PassOnAsync(WhatsAppTemplateAccountRow account, WhatsAppTemplateState row, CancellationToken ct)
    {
        var next = (await channels.ListTemplateAccountsAsync(tenant.TenantId is null, ct)).FirstOrDefault(other => other.WabaId == account.WabaId);
        if (next is null || !await CurrentAsync(next, ct)) return null;
        row.MoveToChannel(next.ChannelId);
        return next;
    }
}
