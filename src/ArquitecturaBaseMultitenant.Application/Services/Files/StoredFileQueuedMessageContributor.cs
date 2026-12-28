using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Services.Files;

/// <summary>Declara cómo corre el borrado de archivos: su cola, su plazo, sus reintentos durante un día y qué pasa si se corta.</summary>
internal sealed class StoredFileQueuedMessageContributor : IQueuedMessageContributor
{
    public IEnumerable<QueuedMessageDefinition> Messages =>
    [
        // Un día de intentos: una caída del almacén de unas horas se recupera sola, sin esperar la pasada diaria.
        QueuedMessageDefinition.For<DeleteStoredFiles>("files.delete-stored-files",
            QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(10), TimeSpan.FromHours(1), TimeSpan.FromDays(1)),
            queue: CoreQueueNames.Files,
            fairness: QueuedMessageFairness.PerItemUntilTurn("Cada sobre borra una página de archivos liberados, pero la limpieza encola todas las páginas de una organización a la vez; pasa a turno en KAN-705 (ADR 0080).")) with { Function = "files", ResolvedBy = QueuedMessageResolution.FilesReleased },
    ];
}
