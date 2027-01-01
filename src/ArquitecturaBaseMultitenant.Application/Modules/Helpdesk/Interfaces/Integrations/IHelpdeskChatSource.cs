using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;

/// <summary>
/// Relee el número verificado, la cuenta activa y los períodos con helpdesk.request y módulo vigente.
/// Para el alta, entrar como esa persona, revalidar bajo bloqueo y recuperar por borrador antes de crear.
/// El comprobante protege también las fotos. Nunca usar un operador o una credencial técnica como autor.
/// </summary>
internal interface IHelpdeskChatSource
{
    bool IsAvailable { get; }
    Task<HelpdeskChatAccount?> ReadAsync(Guid channelId, Guid chatId, CancellationToken ct);
    Task<bool> SubmitOnceAsync(HelpdeskChatSubmission submission, CancellationToken ct);
}
