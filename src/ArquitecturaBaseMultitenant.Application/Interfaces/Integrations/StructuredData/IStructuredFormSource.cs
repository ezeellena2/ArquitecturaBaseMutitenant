using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;

/// <summary>
/// Puerto neutral por el que un canal de atención consulta definiciones estructuradas publicadas y su oferta dinámica para un
/// destinatario, sin acoplarse al módulo que las administra.
/// </summary>
public interface IStructuredFormSource
{
    Task<bool> IsAvailableAsync(CancellationToken ct);

    Task<PagedResult<StructuredFormChoice>> ListSendableAsync(StructuredRecipient recipient, PagedRequest page, CancellationToken ct);

    Task<StructuredSendableForm?> FindSendableAsync(StructuredRecipient recipient, Guid definitionId, Guid versionId, CancellationToken ct);
}
