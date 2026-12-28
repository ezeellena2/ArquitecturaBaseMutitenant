using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Services.Legal;

/// <summary>Declara las señales globales de baja y exportación de datos, sus plazos y los reintentos seguros por referencia.</summary>
internal sealed class LegalQueuedMessageContributor : IQueuedMessageContributor
{
    public IEnumerable<QueuedMessageDefinition> Messages { get; } =
    [
        QueuedMessageDefinition.For<ProcessAccountDeletion>(
            "identity.process-account-deletion",
            QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(30), TimeSpan.FromHours(1), TimeSpan.FromDays(1)),
            requiresKeyRing: false,
            runsAsPlatform: true,
            // Si no le alcanza, otro intento repasa las organizaciones que ya limpió, donde no queda nada, y sigue con la que faltaba.
            executionTimeout: TimeSpan.FromMinutes(5),
            fairness: QueuedMessageFairness.Bounded("Una por baja pedida, para el día en que se cumple, y una por espacio personal con copias retenidas. Mientras corre o si falla, una más para cuando vence su reserva."))
            // Repetirla no borra dos veces: la cuenta se toma con una reserva que se renueva mientras avanza, y cada copia se marca al reemplazarla.
            with { Function = "accounts", OnInterruption = QueuedMessageInterruption.Retry },
        QueuedMessageDefinition.For<PrepareDataExport>(
            "identity.prepare-data-export",
            [TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(1)],
            requiresKeyRing: true,
            runsAsPlatform: true,
            queue: CoreQueueNames.Files,
            executionTimeout: TimeSpan.FromMinutes(5),
            fairness: QueuedMessageFairness.Bounded("Un pedido en preparación por cuenta. Solo la primera publicación encola el aviso."))
            with { Function = "accounts", RetriesFailures = true, OnInterruption = QueuedMessageInterruption.RetryThenClose },
        QueuedMessageDefinition.For<ExpireDataExport>(
            "identity.expire-data-export",
            QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(30), TimeSpan.FromHours(1), TimeSpan.FromDays(1)),
            requiresKeyRing: false,
            runsAsPlatform: true,
            fairness: QueuedMessageFairness.Bounded("Una señal por copia lista, que solo libera el archivo si sigue vinculado y ya venció."))
            with { Function = "accounts", OnInterruption = QueuedMessageInterruption.Retry },
    ];
}
