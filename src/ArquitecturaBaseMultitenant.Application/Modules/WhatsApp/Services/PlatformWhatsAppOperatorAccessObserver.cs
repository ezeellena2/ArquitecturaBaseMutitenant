using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authorization;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// La regla de B12 en Plataforma (KAN-82): las consultas que tenía tomadas un operador que ya no puede atender (le sacaron
/// <c>platform.whatsapp.attend</c>, lo quitaron o lo suspendieron) vuelven a «Sin tomar» en su equipo, en la misma
/// transacción. Toma el lock global de operadores, el mismo que toman «Transferir» y los equipos al elegir a un operador.
/// </summary>
internal sealed class PlatformWhatsAppOperatorAccessObserver(IPlatformWhatsAppChatRepository chats, TimeProvider clock)
    : IPlatformOperatorAccessObserver
{
    public async Task AccessChangedAsync(Guid userId, IReadOnlyCollection<string> effectivePermissions, CancellationToken ct)
    {
        if (effectivePermissions.Contains(PlatformPermissions.WhatsApp.Attend, StringComparer.Ordinal)) return;
        await chats.LockOperatorsAsync(ct);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        foreach (var chat in await chats.ListTakenByAsync(userId, ct)) chat.Transfer(null, null, nowUtc);
    }
}
