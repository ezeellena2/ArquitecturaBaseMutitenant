namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;

public interface IFileStorageStatus
{
    bool IsConfigured { get; }
}
