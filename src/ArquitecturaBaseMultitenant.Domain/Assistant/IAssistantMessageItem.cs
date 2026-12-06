using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Assistant;

/// <summary>Lo que un turno deja con el mensaje del asistente en una organización (la propuesta o el reporte): se borra con él.</summary>
public interface IAssistantMessageItem : ITenantOwned
{
    Guid ConversationId { get; }
    Guid MessageId { get; }
}
