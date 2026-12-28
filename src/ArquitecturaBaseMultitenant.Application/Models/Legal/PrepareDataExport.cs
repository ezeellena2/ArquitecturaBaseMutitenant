using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Models.Legal;

/// <summary>Despierta el pedido global para preparar la copia o retomar una reserva vencida. Solo viaja su referencia.</summary>
public sealed record PrepareDataExport(Guid ExportId) : IQueuedMessage
{
    public Guid? TenantId => null;
}
