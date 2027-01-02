using ArquitecturaBaseMultitenant.Domain.PublicSite;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Carga y guarda la página de la organización activa dentro de una transacción.</summary>
public interface IPublicPageRepository
{
    Task<PublicPage?> GetCurrentAsync(uint expectedVersion, CancellationToken cancellationToken);

    /// <summary>La página tal como está, para escribirle el logo de Marca sin que nadie la esté editando.</summary>
    Task<PublicPage?> FindAsync(CancellationToken cancellationToken);

    void Add(PublicPage page);

    void MarkUpdated(PublicPage page);
}
