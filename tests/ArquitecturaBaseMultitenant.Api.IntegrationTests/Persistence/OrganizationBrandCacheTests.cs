using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Branding;
using ArquitecturaBaseMultitenant.Infrastructure.Caching;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Persistence;

/// <summary>Verifica en dos API con Redis compartido el aislamiento, la invalidación y el recurso a PostgreSQL.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class OrganizationBrandCacheTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_warm_brand_is_tenant_scoped_and_changes_are_visible_after_commit_even_when_one_replica_loses_Redis()
    {
        await using var reader = factory.WithWebHostBuilder(_ => { });
        await using var offline = factory.WithWebHostBuilder(builder => builder.UseSetting("ConnectionStrings:cache", "127.0.0.1:1"));
        var writer = factory.Services;
        var (acme, _) = await OrganizationBrandFixture.CreateAsync(writer, Ct);
        var (beta, _) = await OrganizationBrandFixture.CreateAsync(writer, Ct);
        Assert.Null(await ReadAsync(reader.Services, acme));

        var version = await OrganizationBrandFixture.SaveAsync(writer, acme, 0, "#0000FF", Ct);
        await OrganizationBrandFixture.SaveAsync(writer, beta, 0, "#FF0000", Ct);
        var blue = await ReadAsync(reader.Services, acme);
        Assert.Equal("#0000FF", blue?.Colors.Primary);
        Assert.Equal("#FF0000", (await ReadAsync(reader.Services, beta))?.Colors.Primary);
        var publicGeneration = await GenerationAsync(CacheTags.PublicSites);
        await WaitForRedisAsync(acme);
        Assert.Equal(blue, await ReadAsync(reader.Services, acme));

        version = await OrganizationBrandFixture.SaveAsync(writer, acme, version, "#00AA00", Ct);
        Assert.True(await GenerationAsync(CacheTags.PublicSites) > publicGeneration);
        var updated = await ReadAsync(reader.Services, acme);
        Assert.Equal(version, updated?.Version);
        Assert.Equal("#00AA00", updated?.Colors.Primary);
        Assert.Equal(updated, await ReadAsync(offline.Services, acme));
        Assert.Equal("#FF0000", (await ReadAsync(reader.Services, beta))?.Colors.Primary);

        await OrganizationBrandFixture.SaveAsync(offline.Services, acme, version, null, Ct);
        Assert.Null(await ReadAsync(reader.Services, acme));
    }

    private static async Task<OrganizationBrandSummaryRow?> ReadAsync(IServiceProvider root, Guid tenantId)
    {
        await using var scope = root.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        return await scope.ServiceProvider.GetRequiredService<IOrganizationBrandReader>().FindCurrentAsync(Ct);
    }

    private async Task<long> GenerationAsync(string tag)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().CacheTagVersions.AsNoTracking()
            .Where(row => row.Tag == tag).Select(row => row.Generation).SingleAsync(Ct);
    }

    private async Task WaitForRedisAsync(Guid tenantId)
    {
        var tag = CacheTags.Brand(tenantId);
        var generations = CacheKeyFormat.Generations(
            [await GenerationAsync(CacheTags.Database), await GenerationAsync(tag)]);
        var key = SharedCache.Key(CacheKeys.Brand(tenantId), generations);
        var cache = factory.Services.GetRequiredService<IDistributedCache>();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        while (await cache.GetAsync(key, timeout.Token) is null)
            await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
    }
}
