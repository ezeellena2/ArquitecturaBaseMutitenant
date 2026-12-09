using ArquitecturaBaseMultitenant.Application.Models.Files;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;

public interface IFileUseContributor
{
    IReadOnlyList<FileUseDefinition> Uses { get; }
}
