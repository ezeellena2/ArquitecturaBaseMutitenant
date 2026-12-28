using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Invitations;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Services.Invitations;

/// <summary>Declara cómo corre el aviso que registra el vencimiento de una invitación: cola, plazo, reintentos y qué pasa si se corta.</summary>
internal sealed class InvitationQueuedMessageContributor : IQueuedMessageContributor
{
    public IEnumerable<QueuedMessageDefinition> Messages { get; } =
    [
        QueuedMessageDefinition.For<CheckInvitationExpiries>(
            "invitations.check-expiries",
            QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(30), TimeSpan.FromHours(1), TimeSpan.FromDays(1)),
            requiresKeyRing: false,
            fairness: QueuedMessageFairness.Bounded("Una por minuto y organización en que vence alguna invitación. Cada una anota hasta cien de su organización y, si queda más, deja otra: las que llegan juntas no repiten nada."))
            // Repetirla no anota dos veces: cada invitación se reclama con su bloqueo y su marca se confirma con la entrada.
            with { Function = "invitations", OnInterruption = QueuedMessageInterruption.Retry },
    ];
}
