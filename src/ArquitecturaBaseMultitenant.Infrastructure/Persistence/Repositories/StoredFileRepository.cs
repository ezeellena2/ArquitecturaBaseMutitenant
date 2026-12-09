using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;

internal sealed class StoredFileRepository(ApplicationDbContext context) : IStoredFileRepository
{
    public void Add(StoredFileBase file)
    {
        context.RequireTransaction();
        context.Add(file);
    }
}
