using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Http;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Hosting;

/// <summary>
/// KAN-680: si un proveedor se cae, los mensajes que fallaron juntos no vuelven todos en el mismo instante. Cada espera que
/// el receptor calcula para un reintento queda entre la declarada y un 25 % más, y dos series no son iguales; los clientes HTTP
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
        var checkedMessages = 0;

        foreach (var definition in catalog.All.Where(definition => definition.RetryDelays.Count > 0))
        {
            for (var attempt = 1; attempt <= definition.RetryDelays.Count; attempt++)
            {
                var declared = definition.RetryDelays[attempt - 1];
                var waits = Enumerable.Range(0, Samples)
                    .Select(_ => DispatchReceiver.RetryWait(declared))
                    .ToArray();

                Assert.All(waits, wait => Assert.InRange(wait, declared, declared * (1 + DispatchReceiver.RetryJitter)));
                Assert.True(waits.Distinct().Count() > 1, $"{definition.Identity} vuelve siempre a los {declared} en el intento {attempt}.");
            }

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
}
