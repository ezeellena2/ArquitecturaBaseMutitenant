using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Resources;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>La espera del proveedor se aísla en su cola. Diez pedidos o treinta segundos antes de ceder el turno.</summary>
internal sealed class HelpdeskQueuedMessageContributor : IQueuedMessageContributor, IWorkFunctionContributor
{
    private const string Function = "helpdesk.requests";

    public IEnumerable<WorkFunction> Functions { get; } =
        [new(Function, true, HelpdeskTexts.ResourceManager, HelpdeskFeature.Key)];

    public IEnumerable<QueuedMessageDefinition> Messages { get; } =
    [
        QueuedMessageDefinition.For<SyncHelpdeskRequests>(
            "helpdesk.sync-requests",
            QueuedMessageDefinition.DoublingDelays(TimeSpan.FromSeconds(30), TimeSpan.FromHours(1), TimeSpan.FromDays(1)),
            queue: HelpdeskFeature.Key,
            executionTimeout: TimeSpan.FromMinutes(5),
            fairness: QueuedMessageFairness.PerOrganizationTurn(10, TimeSpan.FromSeconds(30),
                [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15), TimeSpan.FromHours(1)],
                typeof(HelpdeskRequest))) with { Function = Function },
    ];
}
