using System.Net;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Caching;
using ArquitecturaBaseMultitenant.Infrastructure.Caching;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using StackExchange.Redis;
using Testcontainers.Redis;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Hosting;

/// <summary>
/// KAN-470 (ADR 0058): cuando Redis entra en <c>OOM</c> con <c>maxmemory-policy noeviction</c>, <c>PING</c> sigue respondiendo
/// pero las escrituras son rechazadas; las lecturas y cuotas caen a PostgreSQL sin 500 y <c>/health</c> pasa a <c>Degraded</c>
/// (200) mientras <c>/alive</c> sigue en <c>Healthy</c>.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class RedisHealthCheckTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Redis_oom_noeviction_degrades_readiness_without_breaking_requests_and_recovers_after_the_oom_window()
    {
        await using var redis = new RedisBuilder("redis:8.6").Build();
        await redis.StartAsync(Ct);
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero));

        await using (var admin = await ConnectionMultiplexer.ConnectAsync(redis.GetConnectionString() + ",allowAdmin=true"))
        {
            var server = admin.GetServer(admin.GetEndPoints().Single());
            await server.ConfigSetAsync("maxmemory-policy", "noeviction");
            await server.ConfigSetAsync("maxmemory", "1");
        }

        await using var host = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:cache", redis.GetConnectionString());
            builder.UseSetting("Cache:Environment", "oom-" + Guid.NewGuid().ToString("N")[..10]);
            builder.ConfigureTestServices(services =>
            {
                services.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock));
                services.KeepOnlyHealthCheck("cache");
            });
        });
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
        });

        // Forzamos una carga que intenta escribir en Redis bajo OOM: cae a PostgreSQL sin romper y registra el OOM reciente.
        _ = await host.Services.GetRequiredService<ITenantStatusCache>().GetStatusAsync(Guid.CreateVersion7(), Ct);

        using (var alive = await client.GetAsync("/alive", Ct))
        {
            Assert.Equal(HttpStatusCode.OK, alive.StatusCode);
            Assert.Equal("Healthy", await alive.Content.ReadAsStringAsync(Ct));
        }

        clock.Advance(TimeSpan.FromSeconds(3));
        using (var degraded = await client.GetAsync("/health", Ct))
        {
            Assert.Equal(HttpStatusCode.OK, degraded.StatusCode);
            Assert.Equal("Degraded", await degraded.Content.ReadAsStringAsync(Ct));
        }

        // Restauramos memoria y avanzamos más allá de la ventana de degradación OOM: /health vuelve a Healthy.
        await using (var admin = await ConnectionMultiplexer.ConnectAsync(redis.GetConnectionString() + ",allowAdmin=true"))
        {
            var server = admin.GetServer(admin.GetEndPoints().Single());
            await server.ConfigSetAsync("maxmemory", "0");
        }

        clock.Advance(CacheMetrics.OomDegradedWindow + TimeSpan.FromSeconds(5));
        using var recovered = await client.GetAsync("/health", Ct);
        Assert.Equal(HttpStatusCode.OK, recovered.StatusCode);
        Assert.Equal("Healthy", await recovered.Content.ReadAsStringAsync(Ct));
    }
}
