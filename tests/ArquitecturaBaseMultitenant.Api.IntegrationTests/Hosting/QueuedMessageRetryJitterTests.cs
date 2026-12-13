using System.Reflection;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Http;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Wolverine;
using Wolverine.ErrorHandling;
using Wolverine.Runtime;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Hosting;

/// <summary>
/// KAN-680: si un proveedor se cae, los mensajes que fallaron juntos no vuelven todos en el mismo instante. Cada espera que
/// Wolverine arma para un reintento queda entre la declarada y un 25 % más, y dos series no son iguales; los clientes HTTP
/// externos reintentan con azar.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class QueuedMessageRetryJitterTests(ApiFactory factory)
{
    private const int Samples = 40;

    [Fact]
    public void Every_retry_wait_is_stretched_at_random_within_its_margin()
    {
        var catalog = factory.Services.GetRequiredService<QueuedMessageCatalog>();
        var handlers = ((WolverineRuntime)factory.Services.GetRequiredService<IWolverineRuntime>()).Handlers;
        var checkedMessages = 0;

        foreach (var definition in catalog.All.Where(definition => definition.RetryDelays.Count > 0))
        {
            var chain = handlers.ChainFor(definition.MessageType);
            Assert.NotNull(chain);
            var first = definition.RetryDelays[0];

            var waits = Enumerable.Range(0, Samples).Select(_ => FirstRetryWait(chain.Failures, definition.MessageType)).ToArray();

            Assert.All(waits, wait => Assert.InRange(wait, first, first * (1 + QueuedMessageRetryPolicy.RetryJitter)));
            Assert.True(waits.Distinct().Count() > 1, $"{definition.Identity} vuelve siempre a los {first}.");
            checkedMessages++;
        }

        Assert.True(checkedMessages > 0);
    }

    [Fact]
    public void External_http_clients_retry_with_jitter()
    {
        var options = new HttpStandardResilienceOptions();

        ExternalHttpClientExtensions.ConfigureMultiTenantResilience(options, TimeSpan.FromSeconds(10));

        Assert.True(options.Retry.UseJitter);
    }

    /// <summary>La espera que Wolverine agenda tras el primer intento fallido, con el azar ya aplicado.</summary>
    private static TimeSpan FirstRetryWait(FailureRuleCollection failures, Type messageType)
    {
        var envelope = new Envelope { Attempts = 1, MessageType = messageType.FullName };
        var exception = new InvalidOperationException("falla de prueba");
        foreach (var rule in failures)
        {
            if (!rule.Match.Matches(exception)) continue;
            var continuation = rule[1].Build(exception, envelope);
            // ScheduledRetryContinuation es interna de Wolverine: guarda la espera declarada y el azar de la regla, que aplica
            // al agendar. Se leen por reflexión y se aplica el azar igual que Wolverine.
            if (continuation?.GetType().Name != "ScheduledRetryContinuation") continue;
            const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;
            var delay = (TimeSpan)continuation.GetType().GetField("_delay", Fields)!.GetValue(continuation)!;
            var jitter = continuation.GetType().GetField("_jitter", Fields)!.GetValue(continuation);
            if (jitter is null) return delay;
            return (TimeSpan)jitter.GetType().GetMethod("Apply")!.Invoke(jitter, [delay, envelope.Attempts])!;
        }

        throw new InvalidOperationException($"No hay reintento agendado para {messageType.Name}.");
    }
}
