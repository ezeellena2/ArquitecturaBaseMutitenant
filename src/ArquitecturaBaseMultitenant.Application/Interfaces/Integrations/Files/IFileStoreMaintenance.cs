using ArquitecturaBaseMultitenant.Application.Models.Files;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;

/// <summary>Technical journals for a store write whose owning metadata may not have committed yet.</summary>
public interface IFileStoreMaintenance
{
    Task<IReadOnlyList<string>> ListUnconfirmedAsync(string category, DateTime cutoffUtc, CancellationToken ct);
    Task<IReadOnlyList<UnconfirmedFile>> ListUnconfirmedFilesAsync(DateTime cutoffUtc, CancellationToken ct);
    IAsyncEnumerable<IReadOnlyList<UnconfirmedFile>> ReadUnconfirmedFilePagesAsync(DateTime cutoffUtc, CancellationToken ct);
    Task ConfirmAsync(string storageKey, string category, CancellationToken ct);

    /// <summary>
    /// Borra lo que una caída dejó antes del corte a medio anotar en esa categoría. Todavía no tenía contenido ni vínculo, por
    /// eso ninguna lista lo devuelve.
    /// </summary>
    Task DiscardInterruptedAsync(string category, DateTime cutoffUtc, CancellationToken ct);
}
