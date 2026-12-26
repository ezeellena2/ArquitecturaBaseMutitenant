using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Termina el período de espera de un equipo en la misma transacción que lo termina: borra la marca de su aviso, y el próximo chat
/// que espera abre otro período aunque entre enseguida.
/// <para>
/// El orden de los bloqueos es siempre chat, vuelta del aviso y marca. Quien atiende comparte la vuelta: no espera a otra persona
/// que atiende, solo a la vuelta que está marcando, que la toma entera y no bloquea chats. La fila de la marca ordena a dos que
/// atienden los últimos chats a la vez: el segundo ya lee atendido el del primero.
/// </para>
/// </summary>
internal sealed class WhatsAppWaitingNoticeWriter(IWhatsAppTeamNoticeRepository notices, IWhatsAppConversationReader conversations,
    WhatsAppWaitingNoticePolicy policy)
{
    /// <summary>
    /// El chat entra con el bloqueo compartido antes de leer el plazo y el Asistente. Al acortar el plazo o
    /// consumir la señal de un módulo, la vuelta exclusiva espera al commit o el chat ya lee el cambio.
    /// </summary>
    internal Task EnterWaitAsync(bool platform, CancellationToken ct) => notices.LockSharedAsync(platform, ct);

    internal Task ChangeTeamAsync(bool platform, CancellationToken ct) => notices.LockAsync(platform, ct);

    /// <summary>El chat dejó de esperar en ese equipo: si era el último, termina el período.</summary>
    internal async Task CloseIfEmptyAsync(bool platform, Guid teamId, Guid leavingChatId, CancellationToken ct)
    {
        await notices.LockChatAsync(platform, leavingChatId, ct);
        if (await FindAsync(platform, teamId, ct) is { } notice && !await conversations.ExistsOtherWaitingAsync(platform, teamId,
            leavingChatId, await policy.AssistantAttendsAsync(platform, ct), ct))
            notices.Remove(notice);
    }

    /// <summary>Con «No avisar» también termina: al volver a prenderlo, el equipo avisa aunque su bandeja nunca se haya vaciado.</summary>
    internal async Task CloseAsync(bool platform, Guid teamId, CancellationToken ct)
    {
        if (await FindAsync(platform, teamId, ct) is { } notice) notices.Remove(notice);
    }

    private async Task<WhatsAppTeamNoticeBase?> FindAsync(bool platform, Guid teamId, CancellationToken ct)
    {
        await notices.LockSharedAsync(platform, ct);
        return await notices.GetForUpdateAsync(platform, teamId, ct);
    }
}
