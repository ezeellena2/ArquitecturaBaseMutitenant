using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.PublicSite;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Lee solo organizaciones publicadas y activas, sin entrar a ninguna.</summary>
public interface IDirectoryReader
{
    Task<PagedResult<DirectoryEntryRow>> ListAsync(ListDirectoryRequest request, CancellationToken cancellationToken);
    Task<PublicLogoRow?> FindLogoAsync(string slug, CancellationToken cancellationToken);
}
