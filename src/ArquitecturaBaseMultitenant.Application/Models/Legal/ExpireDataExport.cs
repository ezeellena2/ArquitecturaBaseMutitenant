using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Models.Legal;

/// <summary>Al llegar la fecha, el consumidor vuelve a comprobar el pedido antes de liberar el archivo de Plataforma.</summary>
public sealed record ExpireDataExport(Guid ExportId) : IQueuedMessage
{
    public Guid? TenantId => null;
}
