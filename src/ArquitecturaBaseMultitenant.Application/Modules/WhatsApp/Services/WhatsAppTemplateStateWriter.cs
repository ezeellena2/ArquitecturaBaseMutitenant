using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Escribe lo que Meta dice de las plantillas de una cuenta de WhatsApp, dentro de la transacción del llamador y bajo el lock
/// de la cuenta: al crear una, por los webhooks de estado y categoría, y al sincronizar (que además quita las que Meta ya no
/// tiene). Solo cuentas de números vigentes.
/// </summary>
internal sealed class WhatsAppTemplateStateWriter(IWhatsAppTemplateStateRepository states, IWhatsAppChannelReader channels, TimeProvider clock)
{
    /// <summary>Registra como propias las variantes recién aceptadas por Meta en esa cuenta.</summary>
    internal async Task RecordIssuedAsync(string wabaId, IReadOnlyCollection<WhatsAppMetaTemplate> issued, CancellationToken ct)
    {
        if (issued.Count == 0 || !await channels.HasActiveAccountAsync(wabaId, ct)) return;
        await states.LockAsync(wabaId, ct);
        var current = (await states.ListAsync(wabaId, ct)).ToList();
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        foreach (var item in issued)
        {
            var language = WhatsAppTemplateBase.ToMetaLanguage(item.MetaLanguage);
            var state = current.Find(value => value.MetaName == item.MetaName && value.MetaLanguage == language);
            if (state is { SourceTemplateId: not null } or { OperationId: not null } or { ReviewReason: not null }) continue;
            if (state is null)
            {
                state = WhatsAppTemplateState.CreateIssued(wabaId, item.MetaName, language, item.Category ?? WhatsAppTemplateCategory.Utility, nowUtc);
                states.Add(state);
                current.Add(state);
            }
            state.RecordIssued(item.MetaTemplateId, item.Status, item.Category, item.RejectionReason, nowUtc, item.HeaderFormat);
        }
    }

    /// <summary>
    /// Aplica lo que vino de Meta. Con <paramref name="fullListAtUtc"/>, la hora en que se pidió la lista entera de la cuenta,
    /// además quita lo que la lista no trae, salvo lo escrito desde esa hora (una plantilla recién emitida): queda para la próxima.
    /// </summary>
    internal async Task ApplyAsync(string wabaId, IReadOnlyCollection<WhatsAppMetaTemplate> updates, DateTime? fullListAtUtc,
        CancellationToken ct)
    {
        if (!await channels.HasActiveAccountAsync(wabaId, ct)) return;
        await states.LockAsync(wabaId, ct);
        var current = (await states.ListAsync(wabaId, ct)).ToList();
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var seen = new HashSet<(string, string)>();
        var seenNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var update in updates)
        {
            var language = WhatsAppTemplateBase.ToMetaLanguage(update.MetaLanguage);
            seen.Add((update.MetaName, language));
            var state = current.Find(value => value.MetaName == update.MetaName && value.MetaLanguage == language);
            if (state is { SourceTemplateId: not null } or { OperationId: not null } or { ReviewReason: not null }) continue;
            // La hora del aviso, o la de la lista entera de la sincronización: lo más viejo que lo aplicado no pisa nada, y el
            // estado y la categoría se comparan cada uno con su propia hora (KAN-676). Se comparan al segundo: el webhook trae
            // entry.time en segundos enteros y la sincronización, milisegundos; un aviso del mismo segundo que la lista no es
            // más viejo. fullListAtUtc queda exacto para la limpieza de abajo.
            var occurredAtUtc = (update.OccurredAtUtc ?? fullListAtUtc) is { } at ? WhatsAppFeature.TruncateToSecond(at) : (DateTime?)null;
            if (update.Deleted)
            {
                if (state is not null && !state.IsStatusOlderThanApplied(occurredAtUtc)) { states.Remove(state); current.Remove(state); }
                continue;
            }
            seenNames.Add(update.MetaName);
            if (state is null)
            {
                state = WhatsAppTemplateState.Create(wabaId, update.MetaName, language, update.Category ?? WhatsAppTemplateCategory.Utility, nowUtc);
                states.Add(state); current.Add(state);
            }
            state.Apply(update.MetaTemplateId, update.Status, update.Category, update.RejectionReason, nowUtc, occurredAtUtc);
            if (update.HeaderRead) state.ReadHeader(update.HeaderFormat);
        }
        if (fullListAtUtc is { } listedAtUtc)
        {
            foreach (var stale in current.Where(value => value.UpdatedAtUtc < listedAtUtc
                && value.SourceTemplateId is null && value.OperationId is null && value.ReviewReason is null
                && !seen.Contains((value.MetaName, value.MetaLanguage))
                && !(value.PendingDeletion && seenNames.Contains(value.MetaName))).ToArray())
            {
                states.Remove(stale);
            }
        }
    }

    /// <summary>Quita las cuentas donde Meta confirmó el borrado y deja marcadas para reintentar las que fallaron (KAN-306).</summary>
    internal async Task ApplyRemovalAsync(WhatsAppTemplateRemoval removal, string metaName, string metaLanguage,
        WhatsAppTemplateCategory category, CancellationToken ct)
    {
        var confirmed = removal.ConfirmedWabaIds.ToHashSet(StringComparer.Ordinal);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        foreach (var wabaId in confirmed.Concat(removal.PendingWabaIds).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            await states.LockAsync(wabaId, ct);
            var matching = (await states.ListAsync(wabaId, ct)).Where(value => value.MetaName == metaName).ToArray();
            if (matching.Any(row => row.SourceTemplateId is not null || row.OperationId is not null || row.ReviewReason is not null)) continue;
            if (confirmed.Contains(wabaId))
            {
                foreach (var state in matching) states.Remove(state);
                continue;
            }
            if (!await channels.HasActiveAccountAsync(wabaId, ct)) continue;
            if (matching.Length == 0)
            {
                states.Add(WhatsAppTemplateState.CreatePendingDeletion(wabaId, metaName, metaLanguage, category, nowUtc));
                continue;
            }
            foreach (var state in matching) state.MarkPendingDeletion(nowUtc);
        }
    }
}
