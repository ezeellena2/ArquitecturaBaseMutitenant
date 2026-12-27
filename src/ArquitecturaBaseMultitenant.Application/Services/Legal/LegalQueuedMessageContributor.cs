using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Services.Legal;

/// <summary>Declara cómo corre el aviso que cumple una baja a su hora: cola, plazo, reintentos y qué pasa si se corta.</summary>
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
    ];
}
