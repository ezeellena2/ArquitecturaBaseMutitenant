using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Auth;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Services.Auth;

internal sealed class AuthQueuedMessageContributor : IQueuedMessageContributor
{
    private static readonly QueuedMessageDefinition[] Declared =
    [
        QueuedMessageDefinition.For<NotifyAccountRecovery>(
            "identity.notify-account-recovery",
            [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5)],
            requiresKeyRing: true,
            runsAsPlatform: true),
    ];

    public IEnumerable<QueuedMessageDefinition> Messages => Declared;
}
