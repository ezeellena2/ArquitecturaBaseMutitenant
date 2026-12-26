using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Services.Legal;

internal sealed class LegalQueuedMessageContributor : IQueuedMessageContributor
{
    public IEnumerable<QueuedMessageDefinition> Messages { get; } =
    [
        QueuedMessageDefinition.For<ProcessAccountDeletion>(
            "identity.process-account-deletion",
            QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(30), TimeSpan.FromHours(1), TimeSpan.FromDays(1)),
            requiresKeyRing: false,
            runsAsPlatform: true,
            executionTimeout: TimeSpan.FromMinutes(10),
            fairness: QueuedMessageFairness.Bounded("Una por baja pedida, para el día en que se cumple, y una por espacio personal con copias retenidas."))
            // Repetirla no borra dos veces: la cuenta se toma con una reserva que se renueva en cada paso, y cada copia se marca al reemplazarla.
            with { RetriesFailures = true, OnInterruption = QueuedMessageInterruption.Retry },
    ];
}
