using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;

/// <summary>Sugiere pedidos humanos compartidos y abiertos de la organización actual en orden de relevancia.</summary>
public interface IHelpdeskSimilarReader
{
    Task<IReadOnlyList<HelpdeskSimilarItem>> ListAsync(string title, CancellationToken ct);
}
