using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Resources;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Services;

/// <summary>Declara cómo corre el aviso de una credencial que entra en su última semana: cola, plazo, reintentos y qué pasa si se corta.</summary>
internal sealed class IntegrationQueuedMessageContributor : IQueuedMessageContributor, IWorkFunctionContributor
{
    public IEnumerable<WorkFunction> Functions { get; } =
    [
        new("integrations", false, IntegrationsTexts.ResourceManager),
    ];

    public IEnumerable<QueuedMessageDefinition> Messages { get; } =
    [
        QueuedMessageDefinition.For<CheckIntegrationCredentialExpiries>(
            "integrations.check-credential-expiries",
            QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(30), TimeSpan.FromHours(1), TimeSpan.FromDays(1)),
            requiresKeyRing: false,
            fairness: QueuedMessageFairness.Bounded("Una por credencial creada o rotada, para una semana antes de su vencimiento, y una por cada vigente al prender el módulo. Cada una avisa hasta cien y, si queda más, deja otra."))
            // Repetirla no avisa dos veces: cada credencial guarda para qué vencimiento ya se avisó.
            with { Function = "integrations", OnInterruption = QueuedMessageInterruption.Retry },
    ];
}
