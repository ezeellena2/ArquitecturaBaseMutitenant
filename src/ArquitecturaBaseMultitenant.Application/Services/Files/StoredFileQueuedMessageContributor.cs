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
            queue: CoreQueueNames.Files,
            fairness: QueuedMessageFairness.PerItemUntilTurn("Cada sobre borra una página de archivos liberados, pero la limpieza encola todas las páginas de una organización a la vez; pasa a turno en KAN-705 (ADR 0080).")),
    ];
}
