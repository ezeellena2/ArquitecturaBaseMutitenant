using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>El pedido de la ruta con el identificador que la pantalla manda en la dirección.</summary>
public sealed record HelpdeskThreadActionRequest(Guid RequestId, object Body)
{
    public override string ToString() => nameof(HelpdeskThreadActionRequest);
}

/// <summary>El comprobante de un mensaje guardado desde un canal. Solo lleva identificadores.</summary>
public static class HelpdeskMessageReceipts
{
    public const string Kind = "helpdesk:message";

    public static AssistantActionWriteResult Saved(Guid requestId, Guid messageId) =>
        new(new { saved = true }, new IdempotentReference(Kind, messageId, 202, null)) { Path = ReturnUrls.Request(requestId) };
}
