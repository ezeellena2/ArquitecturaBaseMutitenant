using ArquitecturaBaseMultitenant.Application.Models.StructuredData;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;

/// <summary>El canal comprueba que el mismo remitente sigue asociado con la copia al borde de la lectura.</summary>
public interface IStructuredDocumentOriginGuard
{
    Task<bool> IsCurrentAsync(StructuredDocumentOrigin origin, CancellationToken ct);
    /// <summary>Valida el chat y remitente actuales para reclasificar una lectura ya sellada.</summary>
    Task<Guid?> FindCaptureChannelAsync(Guid conversationId, Guid? companyId, StructuredRecipient sender, CancellationToken ct) =>
        Task.FromResult<Guid?>(null);
}

public sealed record StructuredDocumentOrigin(Guid ChannelId, Guid ConversationId, Guid MessageId, Guid FileId, Guid? CompanyId, StructuredRecipient Sender)
{
    public override string ToString() => nameof(StructuredDocumentOrigin);
}
