using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Services.Files;

internal sealed class StoredFileQueuedMessageContributor : IQueuedMessageContributor
{
    public IEnumerable<QueuedMessageDefinition> Messages =>
    [
        QueuedMessageDefinition.For<DeleteStoredFiles>("files.delete-stored-files",
            [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5)],
            fairness: QueuedMessageFairness.Bounded("Cada sobre borra un lote paginado de archivos liberados; la limpieza lo trae de a páginas acotadas.")),
    ];
}
