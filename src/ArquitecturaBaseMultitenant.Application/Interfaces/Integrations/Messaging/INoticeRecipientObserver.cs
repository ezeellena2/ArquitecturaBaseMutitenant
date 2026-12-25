using ArquitecturaBaseMultitenant.Application.Models.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

/// <summary>
/// Puerto neutral para el módulo que guarda avisos sin a quién mandárselos. La unidad de trabajo lo llama antes de confirmar cualquier
/// cambio que pueda darles un destinatario, y el módulo encola ahí su señal con <see cref="IMessageQueue"/>. La señal se emite sin mirar
/// si hay avisos esperando: uno que otra transacción está guardando todavía no se ve.
/// </summary>
public interface INoticeRecipientObserver
{
    Task OnRecipientsChangedAsync(NoticeRecipientChange change, CancellationToken ct);
}
