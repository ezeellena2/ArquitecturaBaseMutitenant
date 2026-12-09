using ArquitecturaBaseMultitenant.Domain.Files;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

public interface IStoredFileRepository
{
    void Add(StoredFileBase file);
}
