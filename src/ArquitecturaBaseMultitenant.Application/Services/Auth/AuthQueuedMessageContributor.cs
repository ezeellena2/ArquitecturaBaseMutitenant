using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Auth;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Services.Auth;

/// <summary>Declara los mensajes de la cuenta y las funciones de las que depende su entrega.</summary>
internal sealed class AuthQueuedMessageContributor : IQueuedMessageContributor
{
    private static readonly QueuedMessageDefinition[] Declared =
    [
        QueuedMessageDefinition.For<NotifyAccountRecovery>(
            "identity.notify-account-recovery",
            [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5)],
            requiresKeyRing: true,
            runsAsPlatform: true,
            fairness: QueuedMessageFairness.Bounded("Una señal de Plataforma sin organización por pedido de recuperación, con su cuota por cuenta.")) with { Function = "accounts", IsDrainSignal = true, OwnedByPlatform = true },
    ];

    public IEnumerable<QueuedMessageDefinition> Messages => Declared;
}
