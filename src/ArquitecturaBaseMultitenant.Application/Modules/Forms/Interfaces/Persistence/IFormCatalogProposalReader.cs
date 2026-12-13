using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

/// <summary>Los datos mínimos que la confirmación de descarte necesita de una propuesta pendiente.</summary>
public interface IFormCatalogProposalReader
{
    Task<FormCatalogProposalRow?> FindAsync(Guid id, CancellationToken ct);

    /// <summary>Hasta dos propuestas del mismo nombre o hasta dos parecidas si no hay coincidencia exacta.</summary>
    Task<IReadOnlyList<FormCatalogProposalRow>> MatchAsync(string name, CancellationToken ct);
}
