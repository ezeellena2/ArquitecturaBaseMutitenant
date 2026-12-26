using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Escribe lo que Meta dice de las plantillas de una cuenta de WhatsApp, dentro de la transacción del llamador y bajo el lock
/// de la cuenta: al crear una, por los webhooks de estado y categoría, y al sincronizar (que además quita las que Meta ya no
/// tiene). Solo cuentas de números vigentes. Si cambia algo que decide si una plantilla sirve, deja el aviso para mirar las difusiones de su
/// organización (trabajo 12).
/// </summary>
internal sealed class WhatsAppTemplateStateWriter(IWhatsAppTemplateStateRepository states, IWhatsAppChannelReader channels,
    WhatsAppBroadcastTriggerIssuer broadcasts, TimeProvider clock)
{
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
        var before = current.ToDictionary(state => state, Usable);
        foreach (var update in updates)
        {
            var language = WhatsAppTemplateBase.ToMetaLanguage(update.MetaLanguage);
            seen.Add((update.MetaName, language));
            var state = current.Find(value => value.MetaName == update.MetaName && value.MetaLanguage == language);
            // La hora del aviso, o la de la lista entera de la sincronización: lo más viejo que lo aplicado no pisa nada, y el
            // estado y la categoría se comparan cada uno con su propia hora (KAN-676). Se comparan al segundo: el webhook trae
            // entry.time en segundos enteros y la sincronización, milisegundos; un aviso del mismo segundo que la lista no es
            // más viejo. fullListAtUtc queda exacto para la limpieza de abajo.
            var occurredAtUtc = (update.OccurredAtUtc ?? fullListAtUtc) is { } at ? WhatsAppFeature.TruncateToSecond(at) : (DateTime?)null;
            if (SkipUpdate(state, update, fullListAtUtc, nowUtc)) continue;
            if (state is { PendingDeletion: true, OperationId: null }) state.RequireReview("legacy_deletion", nowUtc);
            if (update.Deleted)
            {
                if (state is not null && state.OperationId is null && state.ReviewReason is null
                    && !state.IsStatusOlderThanApplied(occurredAtUtc)) { states.Remove(state); current.Remove(state); }
                continue;
            }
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
                && !seen.Contains((value.MetaName, value.MetaLanguage))
                && value.OperationId is null && value.ReviewReason is null).ToArray())
            {
                states.Remove(stale); current.Remove(stale);
            }
        }
        if (before.Any(state => !current.Contains(state.Key) || state.Value != Usable(state.Key))
            && await channels.FindWabaOwnerAsync(wabaId, ct) is { } owner)
            await broadcasts.RecheckAsync(owner.OrganizationId, ct);
    }

    // Lo que mira la regla de envío de una difusión. Una recién llegada no la usa ninguna todavía.
    private static (WhatsAppTemplateStatus, WhatsAppTemplateCategory, WhatsAppTemplateHeaderFormat?) Usable(WhatsAppTemplateState state) =>
        (state.Status, state.Category, state.HeaderFormat);

    private static bool SkipUpdate(WhatsAppTemplateState? state, WhatsAppMetaTemplate update, DateTime? fullListAtUtc, DateTime nowUtc)
    {
        if (state is null) return false;
        if (state.OperationId is not null || state.ReviewReason is not null) return true;
        if (state.UpdatedAtUtc > fullListAtUtc) return true;
        if (state.MetaTemplateId is null || state.MetaTemplateId == update.MetaTemplateId) return false;
        // El webhook de otra generación no da de baja ni aprueba la actual.
        if (fullListAtUtc is null) return true;
        state.RequireReview("identity_changed", nowUtc);
        return false;
    }
}
